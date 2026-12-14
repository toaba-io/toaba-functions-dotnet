using System;
using System.Collections.Generic;

namespace Toaba
{
    /// <summary>Reads lists for generated game data code.</summary>
    public static class GameDataList
    {
        /// <summary>Each value read with <paramref name="read"/>.</summary>
        public static IReadOnlyList<T> Of<T>(IReadOnlyList<GameDataValue> values, Func<GameDataValue, T> read)
        {
            if (values == null || values.Count == 0)
                return Array.Empty<T>();
            var list = new T[values.Count];
            for (var i = 0; i < list.Length; i++)
                list[i] = read(values[i]);
            return list;
        }

        /// <summary>Each value read with <paramref name="read"/>, into a list a record can change.</summary>
        public static List<T> ToList<T>(IReadOnlyList<GameDataValue> values, Func<GameDataValue, T> read)
        {
            var count = values?.Count ?? 0;
            var list = new List<T>(count);
            for (var i = 0; i < count; i++)
                list.Add(read(values![i]));
            return list;
        }
    }
}
