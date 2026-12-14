using System;
using System.Collections.Generic;

namespace Toaba
{
    /// <summary>One deploy of your game data as your functions read it, loaded once and never changed.</summary>
    public sealed class GameDataSnapshot
    {
        readonly GameDataDeploy deploy;
        readonly Dictionary<long, CounterReset?> resets;

        internal string ManifestSha256 { get; }
        internal string Change { get; }
        internal string DefinitionsSha256 { get; }

        internal GameDataDeploy Deploy => deploy;

        /// <param name="deploy">The deploy read, which holds the registered types' tables.</param>
        internal GameDataSnapshot(string manifestSha256, string change, string definitionsSha256, GameDataDeploy deploy, Dictionary<long, CounterReset?> resets)
        {
            ManifestSha256 = manifestSha256;
            Change = change;
            DefinitionsSha256 = definitionsSha256;
            this.deploy = deploy;
            this.resets = resets;
        }

        internal GameDataDocumentTable<T> Documents<T>() where T : GameDataDocument => (GameDataDocumentTable<T>)deploy.Registered(typeof(T));

        internal GameDataSingletonTable<T> Singleton<T>() where T : GameDataSingleton => (GameDataSingletonTable<T>)deploy.Registered(typeof(T));

        /// <exception cref="ToabaException"><c>counter_reset_unsupported</c> when this version can't read the counter's reset.</exception>
        internal CounterReset? Reset(long counter) =>
            !resets.TryGetValue(counter, out var reset)
                ? null
                : reset ?? throw new ToabaException(ErrorCodes.CounterResetUnsupported,
                    $"Counter {counter}'s reset isn't supported by the version of Toaba.Functions these functions were deployed with. Deploy them again.", 500);
    }

    // A template's instances, read into its registered type.
    internal abstract class GameDataTable
    {
        protected GameDataTable(GameDataType type) => Type = type;

        public GameDataType Type { get; }

        /// <summary>Makes room for the template's instances, before they are added.</summary>
        public virtual void Start(int count)
        {
        }

        /// <summary>Reads an instance. Instances come in number order.</summary>
        public abstract void Add(GameDataRow row);
    }

    // A document table, as a reference to an interface reads it.
    internal interface IGameDataDocuments
    {
        IGameDataDocument Get(long number);

        /// <summary>The document with a number, or null.</summary>
        IGameDataDocument? Search(long number);
    }

    internal sealed class GameDataDocumentTable<T> : GameDataTable, IGameDataDocuments where T : GameDataDocument
    {
        readonly Func<GameDataRow, T> read;
        readonly string? keyParameter;
        readonly Dictionary<string, T>? keys;
        T[] documents = Array.Empty<T>();
        int count;

        public GameDataDocumentTable(GameDataType type, Func<GameDataRow, T> read, string? key) : base(type)
        {
            this.read = read;
            keyParameter = key;
            if (key != null)
                keys = new Dictionary<string, T>(StringComparer.Ordinal);
            All = Array.AsReadOnly(documents);
        }

        /// <summary>The documents in number order.</summary>
        public IReadOnlyList<T> All { get; private set; }

        public override void Start(int count)
        {
            documents = new T[count];
            All = Array.AsReadOnly(documents);
        }

        public override void Add(GameDataRow row)
        {
            var document = read(row);
            document.Number = row.Number;
            documents[count++] = document;
            if (keys != null && row.Value(keyParameter!).Text() is { } found)
                keys.TryAdd(found, document);
        }

        IGameDataDocument IGameDataDocuments.Get(long number) => Get(number);

        IGameDataDocument? IGameDataDocuments.Search(long number) => Search(number);

        public T Get(long number) => Search(number)
            ?? throw new ToabaException(ErrorCodes.NotFound, $"The game data has no instance {number} of template {Type.Label}.");

        /// <summary>The document with a number, or null.</summary>
        public T? Search(long number)
        {
            int low = 0, high = count - 1;
            while (low <= high)
            {
                var middle = low + (high - low) / 2;
                var found = documents[middle].Number;
                if (found == number)
                    return documents[middle];
                if (found < number)
                    low = middle + 1;
                else
                    high = middle - 1;
            }
            return null;
        }

        public T Find(string key) => Lookup(key)
            ?? throw new ToabaException(ErrorCodes.NotFound, $"The game data has no instance of template {Type.Label} with key {key}.");

        /// <summary>The document whose key parameter holds a key, or null.</summary>
        public T? Lookup(string key)
        {
            if (keys == null)
                throw new InvalidOperationException($"Template {Type.Label} has no key parameter: get its instances by number.");
            return key != null && keys.TryGetValue(key, out var document) ? document : null;
        }
    }

    internal sealed class GameDataSingletonTable<T> : GameDataTable where T : GameDataSingleton
    {
        readonly Func<GameDataRow, T> read;
        T? value;

        public GameDataSingletonTable(GameDataType type, Func<GameDataRow, T> read) : base(type) => this.read = read;

        public override void Add(GameDataRow row) => value ??= read(row);

        public T Get() => value ?? throw new ToabaException(ErrorCodes.NotFound, $"The game data has no instance of template {Type.Label}.");
    }
}
