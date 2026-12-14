using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Toaba
{
    /// <summary>What generated game data code was made from, and how it reads each template.</summary>
    public static class GameDataSchema
    {
        /// <summary>The format of generated code this runtime reads.</summary>
        internal const int Format = 1;

        static volatile GameDataRegistration? registered;

        /// <summary>
        /// Registers what the generated code was made from and how each template is read.
        /// Registering again replaces what was registered, from the next deploy read.
        /// </summary>
        /// <exception cref="ArgumentException">When the code is of another format or reads a template twice.</exception>
        public static void Register(string bookmark, string definitionsSha256, int format, params GameDataType[] types)
        {
            types ??= Array.Empty<GameDataType>();
            var refusal = format != Format
                ? $"The generated game data code is format {format}, and this version of Toaba.Functions reads format {Format}. Generate the code again."
                : Repeated(types);
            registered = refusal == null
                ? new GameDataRegistration(bookmark, definitionsSha256, types, null)
                : new GameDataRegistration(null, null, Array.Empty<GameDataType>(), refusal);
            if (refusal != null)
                throw new ArgumentException(refusal, format != Format ? nameof(format) : nameof(types));
        }

        /// <summary>The last registration, or null.</summary>
        internal static GameDataRegistration? Registered => registered;

        /// <summary>The registered player data type, running its assembly's module initializer first when needed.</summary>
        internal static GameDataType Record(Type type)
        {
            RuntimeHelpers.RunModuleConstructor(type.Module.ModuleHandle);
            return registered?.Records.TryGetValue(type, out var found) == true
                ? found!
                : throw new InvalidOperationException(
                    registered?.Refusal ?? $"{type.Name} isn't registered player data. Generate the game data code again.");
        }

        static string? Repeated(GameDataType[] types)
        {
            var templates = new HashSet<long>();
            foreach (var type in types)
                if (!templates.Add(type.Template))
                    return $"The generated game data code reads template {type.Template} twice. Generate the code again.";
            return null;
        }
    }

    /// <summary>How generated game data code reads a template's instances.</summary>
    public abstract class GameDataType
    {
        readonly Func<GameDataType, GameDataTable>? newTable;

        GameDataType(long template, string name, Type type, Func<GameDataType, GameDataTable>? newTable,
            Func<GameDataRow, PlayerData>? readRecord, Action<PlayerData, RecordWriter>? writeRecord)
        {
            Template = template;
            Name = name;
            Type = type;
            this.newTable = newTable;
            ReadRecord = readRecord;
            WriteRecord = writeRecord;
        }

        internal long Template { get; }
        internal string Name { get; }
        internal Type Type { get; }
        internal Func<GameDataRow, PlayerData>? ReadRecord { get; }
        internal Action<PlayerData, RecordWriter>? WriteRecord { get; }

        /// <summary>A document template, read with <paramref name="read"/>, found by the text parameter <paramref name="key"/> when it has one.</summary>
        public static GameDataType Document<T>(long template, string name, Func<GameDataRow, T> read, string? key = null)
            where T : GameDataDocument
        {
            if (read == null)
                throw new ArgumentNullException(nameof(read));
            return new Registered(template, name, typeof(T), type => new GameDataDocumentTable<T>(type, read, key), null, null);
        }

        /// <summary>A singleton template, read with <paramref name="read"/>.</summary>
        public static GameDataType Singleton<T>(long template, string name, Func<GameDataRow, T> read)
            where T : GameDataSingleton
        {
            if (read == null)
                throw new ArgumentNullException(nameof(read));
            return new Registered(template, name, typeof(T), type => new GameDataSingletonTable<T>(type, read), null, null);
        }

        /// <summary>A player data template, its records read with <paramref name="read"/> and written with <paramref name="write"/>.</summary>
        public static GameDataType Record<T>(long template, string name, Func<GameDataRow, T> read, Action<T, RecordWriter> write)
            where T : PlayerData
        {
            if (read == null)
                throw new ArgumentNullException(nameof(read));
            if (write == null)
                throw new ArgumentNullException(nameof(write));
            return new Registered(template, name, typeof(T), null, read, (value, writer) => write((T)value, writer));
        }

        /// <summary>An empty table for one deploy's instances of the template; null for player data, which a deploy has none of.</summary>
        internal GameDataTable? NewTable() => newTable?.Invoke(this);

        /// <summary>How warnings and errors name the template, such as "Hero (2)".</summary>
        internal string Label => $"{Name} ({Template})";

        sealed class Registered : GameDataType
        {
            public Registered(long template, string name, Type type, Func<GameDataType, GameDataTable>? newTable,
                Func<GameDataRow, PlayerData>? readRecord, Action<PlayerData, RecordWriter>? writeRecord)
                : base(template, name, type, newTable, readRecord, writeRecord)
            {
            }
        }
    }

    // What generated code registered, or why its registration was refused.
    internal sealed class GameDataRegistration
    {
        public GameDataRegistration(string? bookmark, string? definitionsSha256, IReadOnlyList<GameDataType> types, string? refusal)
        {
            Bookmark = bookmark;
            DefinitionsSha256 = definitionsSha256;
            Types = types;
            Refusal = refusal;
            Records = types.Where(type => type.ReadRecord != null).ToDictionary(type => type.Type);
        }

        public string? Bookmark { get; }
        public string? DefinitionsSha256 { get; }
        public IReadOnlyList<GameDataType> Types { get; }
        public Dictionary<Type, GameDataType> Records { get; }
        public string? Refusal { get; }
    }
}
