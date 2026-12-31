namespace Toaba
{
    /// <summary>A reference to an instance of type or interface <typeparamref name="T"/>, resolved in the deploy it was read from, else in the call's.</summary>
    public readonly struct Ref<T> where T : class, IGameDataDocument
    {
        readonly IGameDataDocuments[]? tables; // the table of T, or of each type that implements T
        readonly GameDataDeploy? unregistered; // the deploy, when no registered type is or implements T

        Ref(long number, GameDataDeploy? deploy)
        {
            Number = number;
            tables = deploy?.Documents(typeof(T));
            unregistered = tables == null ? deploy : null;
        }

        /// <summary>
        /// The reference the value holds, in the deploy the value belongs to. Its number is 0 when
        /// the value is absent or holds another type.
        /// </summary>
        public static Ref<T> Of(GameDataValue value) => new Ref<T>(value.Reference() ?? 0, value.Deploy);

        /// <summary>A reference to the document, or none for null.</summary>
        public static Ref<T> Of(T? document) => new Ref<T>(document?.Number ?? 0, null);

        /// <summary>A reference to the document, or none for null.</summary>
        public static implicit operator Ref<T>(T? document) => Of(document);

        /// <summary>The number of the instance referred to; 0 for none.</summary>
        public long Number { get; }

        /// <summary>The instance referred to.</summary>
        /// <exception cref="ToabaException"><c>not_found</c> when the number is 0 or the deploy has no such instance of <typeparamref name="T"/>.</exception>
        public T Value
        {
            get
            {
                if (Number == 0)
                    throw new ToabaException(ErrorCodes.NotFound, $"The reference to {typeof(T).Name} is empty.");
                if (tables != null)
                    return Find(tables);
                var deploy = unregistered ?? GameData.Snapshot.Deploy;
                return Find(deploy.Documents(typeof(T)) ?? throw deploy.NotRegistered(typeof(T)));
            }
        }

        T Find(IGameDataDocuments[] found)
        {
            if (found.Length == 1)
                return (T)found[0].Get(Number);
            foreach (var table in found)
                if (table.Search(Number) is { } document)
                    return (T)document;
            throw new ToabaException(ErrorCodes.NotFound, $"The game data has no {typeof(T).Name} numbered {Number}.");
        }
    }
}
