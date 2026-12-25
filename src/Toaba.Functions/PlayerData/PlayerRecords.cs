using System.Buffers;
using System.Buffers.Binary;
using System.Text.Json;
using StoredRecord = (long Template, string Key, System.ReadOnlyMemory<byte> Data, System.DateTimeOffset CreateTime, System.DateTimeOffset UpdateTime);

namespace Toaba.Functions;

// A read record changed when its class writes it differently from the stored record.
internal sealed class PlayerRecords
{
    const int MaxBytes = 16_384;
    const int MaxCount = 1_000;
    const int MaxBytesInAll = 262_144;

    static readonly SearchValues<char> KeyCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-");
    static readonly Comparer<StoredRecord> Order = Comparer<StoredRecord>.Create(static (a, b) =>
        a.Template != b.Template ? a.Template.CompareTo(b.Template) : string.CompareOrdinal(a.Key, b.Key));

    readonly StoredRecord[] stored; // by template, then key
    readonly Dictionary<(long Template, string Key), Held> held = [];
    GameDataReader.PartReader? reader;
    UInt128 lastKey;

    public PlayerRecords(StoredRecord[] stored)
    {
        Array.Sort(stored, Order);
        this.stored = stored;
    }

    public T Add<T>(T record, string? key) where T : PlayerRecord
    {
        ArgumentNullException.ThrowIfNull(record);
        var type = GameDataSchema.Record(record.GetType());
        if (record.Key is { } current && held.TryGetValue((type.Template, current), out var same) && same.Value == record && !same.Removed)
            throw new ArgumentException($"The {type.Name} record is the player's already, with key {current}.", nameof(record));
        if (key is null)
            key = NewKey();
        else if (key.Length is < 1 or > 64 || key.AsSpan().ContainsAnyExcept(KeyCharacters))
            throw new ArgumentException($"A record's key is 1 to 64 letters, digits, _ or -, not \"{key}\".", nameof(key));
        if (Exists(type.Template, key))
            throw new ArgumentException($"The player has a {type.Name} record with key {key} already.", nameof(key));
        var at = Index(type.Template, key);
        held[(type.Template, key)] = new Held(record, type, at) { Added = at < 0 };
        record.Key = key;
        return record;
    }

    public IReadOnlyList<T> All<T>() where T : PlayerRecord
    {
        var type = GameDataSchema.Record(typeof(T));
        var all = new List<T>();
        for (var i = First(type.Template); i < stored.Length && stored[i].Template == type.Template; i++)
            if (Read(i, type) is { Removed: false } found)
                all.Add((T)found.Value);
        foreach (var found in held.Values)
            if (found is { Stored: -1, Removed: false } && found.Type.Template == type.Template)
                all.Add((T)found.Value);
        all.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
        return all;
    }

    public T? Find<T>(string key) where T : PlayerRecord => (T?)Lookup(GameDataSchema.Record(typeof(T)), key);

    public bool Remove(PlayerRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Key is null)
            return false;
        var template = GameDataSchema.Record(record.GetType()).Template;
        if (!held.TryGetValue((template, record.Key), out var found) || found.Value != record || found.Removed)
            return false;
        found.Removed = true;
        return true;
    }

    public T Get<T>() where T : PlayerSingleton
    {
        var type = GameDataSchema.Record(typeof(T));
        if (Lookup(type, "") is { } found)
            return (T)found;
        var value = type.ReadRecord!(GameDataRow.Empty);
        held[(type.Template, "")] = new Held(value, type, -1);
        return (T)value;
    }

    /// <summary>The records to store, or null to delete; fails with <c>record_limit_exceeded</c> over a limit.</summary>
    public List<(long Template, string Key, byte[]? Data)> Changes()
    {
        var changes = new List<(long Template, string Key, byte[]? Data)>();
        if (held.Count == 0)
            return changes;
        ArrayBufferWriter<byte> after = new(), before = new();
        using var json = new Utf8JsonWriter(after);
        var writer = new RecordWriter(json);
        long count = stored.Length, inAll = 0;
        foreach (var record in stored)
            inAll += record.Data.Length;
        foreach (var ((template, key), found) in held)
        {
            var was = found.Stored < 0 ? (ReadOnlyMemory<byte>?)null : stored[found.Stored].Data;
            if (found.Removed)
            {
                if (was is { } gone)
                {
                    changes.Add((template, key, null));
                    count--;
                    inAll -= gone.Length;
                }
                continue;
            }
            Write(found.Value, found.Type, after);
            if (!found.Added)
            {
                Write(found.Type.ReadRecord!(was is { } data ? Row(data) : GameDataRow.Empty), found.Type, before);
                if (after.WrittenSpan.SequenceEqual(before.WrittenSpan))
                    continue;
            }
            if (after.WrittenCount > MaxBytes)
                throw Exceeded($"The {found.Type.Name} record{(key.Length == 0 ? "" : $" with key {key}")} is {after.WrittenCount} bytes, over the limit of {MaxBytes} bytes per record.");
            changes.Add((template, key, after.WrittenSpan.ToArray()));
            count += was is null ? 1 : 0;
            inAll += after.WrittenCount - (was?.Length ?? 0);
        }
        if (count > MaxCount)
            throw Exceeded($"Writing {Written(changes)} records would give the player {count} records, over the limit of {MaxCount}.");
        if (inAll > MaxBytesInAll)
            throw Exceeded($"Writing {Written(changes)} records would give the player {inAll} bytes of records, over the limit of {MaxBytesInAll} in all.");
        return changes;

        void Write(PlayerData value, GameDataType type, ArrayBufferWriter<byte> buffer)
        {
            buffer.ResetWrittenCount();
            json.Reset(buffer);
            writer.Record = type.Name;
            json.WriteStartObject();
            type.WriteRecord!(value, writer);
            json.WriteEndObject();
            json.Flush();
        }
    }

    /// <summary>The records as stored once this call's changes are, at <paramref name="time"/>.</summary>
    public StoredRecord[] After(DateTimeOffset time)
    {
        var kept = stored.ToDictionary(record => (record.Template, record.Key));
        foreach (var (template, key, data) in Changes())
            if (data is null)
                kept.Remove((template, key));
            else
                kept[(template, key)] = (template, key, data, kept.TryGetValue((template, key), out var was) ? was.CreateTime : time, time);
        return [.. kept.Values];
    }

    PlayerData? Lookup(GameDataType type, string key)
    {
        if (held.TryGetValue((type.Template, key), out var found))
            return found.Removed ? null : found.Value;
        var at = Index(type.Template, key);
        return at < 0 ? null : Read(at, type).Value;
    }

    bool Exists(long template, string key) =>
        held.TryGetValue((template, key), out var found) ? !found.Removed : Index(template, key) >= 0;

    Held Read(int at, GameDataType type)
    {
        var (template, key, data, createTime, updateTime) = stored[at];
        if (held.TryGetValue((template, key), out var found))
            return found;
        var value = type.ReadRecord!(Row(data));
        if (value is PlayerRecord record)
            record.Key = key;
        value.CreateTime = createTime;
        value.UpdateTime = updateTime;
        return held[(template, key)] = new Held(value, type, at);
    }

    GameDataRow Row(ReadOnlyMemory<byte> data) => (reader ??= GameDataReader.RecordReader()).ReadOne(data.Span);

    string NewKey()
    {
        Span<byte> bytes = stackalloc byte[16];
        Guid.CreateVersion7().TryWriteBytes(bytes, bigEndian: true, out _);
        var key = BinaryPrimitives.ReadUInt128BigEndian(bytes);
        lastKey = key > lastKey ? key : lastKey + 1;
        BinaryPrimitives.WriteUInt128BigEndian(bytes, lastKey);
        return Convert.ToHexStringLower(bytes);
    }

    int Index(long template, string key) => Math.Max(-1, Array.BinarySearch(stored, (template, key, default, default, default), Order));

    int First(long template)
    {
        var at = Array.BinarySearch(stored, (template, "", default, default, default), Order);
        return at < 0 ? ~at : at;
    }

    string Written(List<(long Template, string Key, byte[]? Data)> changes) =>
        string.Join(", ", changes.Where(change => change.Data is not null).Select(change => held[(change.Template, change.Key)].Type.Name).Distinct());

    static ToabaException Exceeded(string message) => new(ErrorCodes.RecordLimitExceeded, message, 409);

    sealed class Held(PlayerData value, GameDataType type, int stored)
    {
        public PlayerData Value { get; } = value;
        public GameDataType Type { get; } = type;
        public int Stored { get; } = stored; // the index of the stored record, -1 for none
        public bool Added { get; init; }
        public bool Removed { get; set; }
    }
}
