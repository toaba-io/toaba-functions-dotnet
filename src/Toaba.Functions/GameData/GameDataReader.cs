using System.Collections.Concurrent;
using System.Text.Json;

namespace Toaba;

// Reads a deploy into typed objects through the registered types, a few templates at a
// time. Templates no registered type reads are skipped, and each template's rows are dropped once read.
internal static class GameDataReader
{
    /// <param name="folder">Where the deploy's files are, as files/&lt;sha256&gt;.</param>
    /// <param name="manifestSha256">The deploy's manifest's hash, which names the deploy.</param>
    /// <param name="schema">What generated code registered, or null.</param>
    /// <param name="log">Where warnings about reads go.</param>
    /// <exception cref="ToabaException"><c>game_data_not_loaded</c> when a file of the deploy isn't in the folder.</exception>
    public static async Task<GameDataSnapshot> ReadAsync(
        string folder, string manifestSha256, GameDataRegistration? schema, Action<string>? log, CancellationToken cancellation)
    {
        GameDataManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<GameDataManifest>(await ReadFileAsync(folder, manifestSha256, .., cancellation), GameDataManifest.Json)
                ?? throw GameDataManifest.Unreadable($"manifest {manifestSha256}");
        }
        catch (JsonException)
        {
            throw GameDataManifest.Unreadable($"manifest {manifestSha256}");
        }
        GameDataManifest.RequireFormat(manifest.Format);
        if (!manifest.IsValid())
            throw GameDataManifest.Unreadable($"manifest {manifestSha256}");

        var deploy = new GameDataDeploy(schema, log);
        var interning = new Interning();
        var places = new ConcurrentDictionary<GameDataTable, Dictionary<long, GameDataPlace>>();
        await Parallel.ForEachAsync(
            manifest.Templates!.Where(template => deploy.Table(template.Id) is not null),
            cancellation,
            async (template, token) =>
            {
                var rows = new List<GameDataRow>(template.Parts!.Sum(part => part.Count));
                var inParts = new Dictionary<long, GameDataPlace>(rows.Capacity);
                foreach (var part in template.Parts!)
                    new PartReader(template.Id, part, deploy, interning).Read(await ReadFileAsync(folder, part.Sha256!, .., token), rows, inParts);
                if (!InOrder(rows))
                    rows.Sort((a, b) => a.Number.CompareTo(b.Number));
                var table = deploy.Table(template.Id)!;
                table.Start(rows.Count);
                foreach (var row in rows)
                    table.Add(row);
                places[table] = inParts;
            });

        var definitionsSha256 = manifest.Definitions!.Sha256!;
        if (schema?.DefinitionsSha256 is { } generatedFrom && !string.Equals(generatedFrom, definitionsSha256, StringComparison.OrdinalIgnoreCase))
            log?.Invoke($"The game data deploy {manifestSha256} has definitions different from the ones its code was generated from, " +
                $"of bookmark {schema.Bookmark}. Generate the game data code again.");
        var resets = new Dictionary<long, CounterReset?>();
        foreach (var counter in manifest.Counters ?? [])
            if (counter is { Reset.ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) })
            {
                var reset = CounterReset.Read(counter.Reset);
                resets[counter.Number] = reset;
                if (reset is null)
                    log?.Invoke($"Game data counter {counter.Number} resets by {counter.Reset.GetRawText()}, which this version of Toaba.Functions can't read: setting it fails.");
            }
        return deploy.Snapshot(manifestSha256, manifest.Change!, definitionsSha256, resets, new GameDataOverrides(folder, deploy, places, new SealedInstances(folder, manifest.Sealed)));
    }

    public static async Task<byte[]> ReadFileAsync(string folder, string sha256, Range range, CancellationToken cancellation)
    {
        try
        {
            if (StoredFile.IsSha256(sha256))
            {
                await using var file = File.OpenRead(Path.Combine(folder, "files", sha256));
                var (start, length) = range.GetOffsetAndLength(checked((int)file.Length));
                var bytes = new byte[length];
                file.Position = start;
                await file.ReadExactlyAsync(bytes, cancellation);
                return bytes;
            }
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
        }
        throw new ToabaException(ErrorCodes.GameDataNotLoaded, $"Game data file {sha256} isn't in {folder}.");
    }

    static bool InOrder(List<GameDataRow> rows)
    {
        for (var i = 1; i < rows.Count; i++)
            if (rows[i - 1].Number > rows[i].Number)
                return false;
        return true;
    }

    // Parameter IDs and the sorted sets of them, held once for all the rows of a deploy, whose
    // templates are read in parallel.
    internal sealed class Interning
    {
        readonly ConcurrentDictionary<string, string> names = new(StringComparer.Ordinal);
        readonly ConcurrentDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> namesByChars;
        readonly ConcurrentDictionary<Ids, string[]> sets = new();

        public Interning() => namesByChars = names.GetAlternateLookup<ReadOnlySpan<char>>();

        /// <summary>The property name or string the reader is on.</summary>
        public string Name(ref Utf8JsonReader reader)
        {
            Span<char> buffer = stackalloc char[128];
            if (reader.ValueSpan.Length <= buffer.Length && !reader.HasValueSequence)
            {
                var chars = buffer[..reader.CopyString(buffer)];
                return namesByChars.TryGetValue(chars, out var held) ? held : Add(chars.ToString());
            }
            return Add(reader.GetString()!);
        }

        public string ComponentPath(string parent, string id) => Add(parent + "." + id);

        public string[] Set(string[] ids, int count)
        {
            if (sets.TryGetValue(new Ids(ids, count), out var held))
                return held;
            var set = ids[..count];
            return sets.GetOrAdd(new Ids(set, count), set);
        }

        string Add(string name) => names.GetOrAdd(name, name);

        readonly struct Ids(string[] ids, int count) : IEquatable<Ids>
        {
            ReadOnlySpan<string> Span => ids.AsSpan(0, count);

            public bool Equals(Ids other) => Span.SequenceEqual(other.Span);

            public override bool Equals(object? other) => other is Ids set && Equals(set);

            public override int GetHashCode()
            {
                var hash = new HashCode();
                foreach (var id in Span)
                    hash.Add(id);
                return hash.ToHashCode();
            }
        }
    }

    static readonly Interning RecordIds = new();
    static readonly object True = true;
    static readonly object False = false;

    /// <summary>Reads a player's records, each an object of parameter ID to value; one reader serves one call.</summary>
    public static PartReader RecordReader() => new(0, null, null, RecordIds);

    // Reads a part's instances, or a player's records, keeping only each value.
    internal sealed class PartReader(long template, GameDataPartFile? part, GameDataDeploy? deploy, Interning interning)
    {
        readonly List<Scratch> scratch = []; // one per nesting depth

        string File => $"part {part!.Part} of template {template} ({part.Sha256})";

        /// <summary>One instance, or a player's record.</summary>
        public GameDataRow ReadOne(ReadOnlySpan<byte> json)
        {
            var reader = new Utf8JsonReader(json);
            Expect(Next(ref reader), JsonTokenType.StartObject);
            return Row(ref reader, null, null, 0);
        }

        public void Read(ReadOnlySpan<byte> json, List<GameDataRow> rows, Dictionary<long, GameDataPlace> places)
        {
            var reader = new Utf8JsonReader(json);
            long? format = null, partTemplate = null, partNumber = null;
            var instances = false;
            try
            {
                Expect(Next(ref reader), JsonTokenType.StartObject);
                while (Next(ref reader) == JsonTokenType.PropertyName)
                {
                    if (reader.ValueTextEquals("format"u8))
                        format = Integer(ref Advance(ref reader));
                    else if (reader.ValueTextEquals("template"u8))
                        partTemplate = Integer(ref Advance(ref reader));
                    else if (reader.ValueTextEquals("part"u8))
                        partNumber = Integer(ref Advance(ref reader));
                    else if (reader.ValueTextEquals("instances"u8))
                    {
                        Instances(ref Advance(ref reader), rows, places);
                        instances = true;
                    }
                    else
                        Advance(ref reader).Skip();
                }
            }
            catch (Exception error) when (error is ToabaException or JsonException or FormatException or InvalidOperationException)
            {
                // Data of another format may not parse at all.
                if (format is not null)
                    GameDataManifest.RequireFormat(format);
                throw GameDataManifest.Unreadable(File);
            }
            GameDataManifest.RequireFormat(format);
            if (!instances || partTemplate != template || partNumber != part!.Part)
                throw GameDataManifest.Unreadable(File);
        }

        void Instances(ref Utf8JsonReader reader, List<GameDataRow> rows, Dictionary<long, GameDataPlace> places)
        {
            Expect(reader.TokenType, JsonTokenType.StartArray);
            while (Next(ref reader) != JsonTokenType.EndArray)
            {
                Expect(reader.TokenType, JsonTokenType.StartObject);
                var start = (int)reader.TokenStartIndex;
                var row = Row(ref reader, null, null, 0);
                rows.Add(row);
                places[row.Number] = new(part!, start..(int)reader.BytesConsumed);
            }
        }

        // An instance's row when instance is null, otherwise a component's.
        GameDataRow Row(ref Utf8JsonReader reader, GameDataRow? instance, string? path, int depth)
        {
            if (scratch.Count == depth)
                scratch.Add(new Scratch());
            var values = scratch[depth];
            values.Count = 0;
            var row = new GameDataRow(template, deploy, instance, path);
            long? number = null;
            while (Next(ref reader) == JsonTokenType.PropertyName)
            {
                if (instance is null && part is not null && reader.ValueTextEquals("id"u8))
                {
                    number = Integer(ref Advance(ref reader));
                    continue;
                }
                var id = interning.Name(ref reader);
                if (Value(ref Advance(ref reader), instance ?? row, path, id, depth) is { } value)
                    values.Add(id, value);
            }
            if (instance is null && part is not null && number is null)
                throw Unreadable();
            values.Sort();
            row.Fill(number ?? 0, interning.Set(values.Ids, values.Count), values.Values[..values.Count]);
            return row;
        }

        // A component's path is its parameter ID, after its parent component's path.
        object? Value(ref Utf8JsonReader reader, GameDataRow instance, string? parent, string id, int depth)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.String:
                    return reader.GetString();
                case JsonTokenType.True:
                    return True;
                case JsonTokenType.False:
                    return False;
                case JsonTokenType.Number:
                    // Beyond 64 bits it reads as a decimal.
                    return reader.TryGetInt64(out var integer) ? integer : (object)reader.GetDouble();
                case JsonTokenType.Null:
                    return null;
                case JsonTokenType.StartObject:
                    return Row(ref reader, instance, parent is null ? id : interning.ComponentPath(parent, id), depth + 1);
                case JsonTokenType.StartArray:
                    var items = new List<object?>();
                    while (Next(ref reader) != JsonTokenType.EndArray)
                        items.Add(Value(ref reader, instance, parent, id, depth));
                    return items.ToArray();
                default:
                    throw Unreadable();
            }
        }

        long Integer(ref Utf8JsonReader reader) =>
            reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var number) ? number : throw Unreadable();

        ref Utf8JsonReader Advance(ref Utf8JsonReader reader)
        {
            Next(ref reader);
            return ref reader;
        }

        JsonTokenType Next(ref Utf8JsonReader reader) => reader.Read() ? reader.TokenType : throw Unreadable();

        void Expect(JsonTokenType token, JsonTokenType expected)
        {
            if (token != expected)
                throw Unreadable();
        }

        Exception Unreadable() =>
            part is null ? new JsonException("A player's record isn't an object of parameter IDs to values.") : GameDataManifest.Unreadable(File);
    }

    // A row's values as they are read, before they are sorted by parameter ID.
    sealed class Scratch
    {
        public string[] Ids = new string[16];
        public object[] Values = new object[16];
        public int Count;

        public void Add(string id, object value)
        {
            if (Count == Ids.Length)
            {
                Array.Resize(ref Ids, Count * 2);
                Array.Resize(ref Values, Count * 2);
            }
            Ids[Count] = id;
            Values[Count++] = value;
        }

        public void Sort()
        {
            for (var i = 1; i < Count; i++)
                if (string.CompareOrdinal(Ids[i - 1], Ids[i]) > 0)
                {
                    Array.Sort(Ids, Values, 0, Count, StringComparer.Ordinal);
                    return;
                }
        }
    }
}
