using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    /// <summary>
    /// Instance-style access to <see cref="Array"/> helpers. Validation and exceptions follow <see cref="Array"/>.
    /// </summary>
    public static class ArrayHelper
    {
        private const int _findAllInitialCapacity = 16;
        // After 64K staged matches, a large unprocessed tail uses a private result buffer.
        private const int _findAllPooledMaxLength = 64 * 1024;

        // Value search.
        [MethodImpl(Opt.Inline)] public static int IndexOf<T>(this T[] collection, T item) => Array.IndexOf(collection, item);
        [MethodImpl(Opt.Inline)] public static int IndexOf<T>(this T[] collection, T item, int index) => Array.IndexOf(collection, item, index);
        [MethodImpl(Opt.Inline)] public static int IndexOf<T>(this T[] collection, T item, int index, int count) => Array.IndexOf(collection, item, index, count);
        [MethodImpl(Opt.Inline)] public static int LastIndexOf<T>(this T[] collection, T item) => Array.LastIndexOf(collection, item);
        [MethodImpl(Opt.Inline)] public static int LastIndexOf<T>(this T[] collection, T item, int index) => Array.LastIndexOf(collection, item, index);
        [MethodImpl(Opt.Inline)] public static int LastIndexOf<T>(this T[] collection, T item, int index, int count) => Array.LastIndexOf(collection, item, index, count);
        [MethodImpl(Opt.Inline)] public static bool Contains<T>(this T[] collection, T item) => Array.IndexOf(collection, item) != -1;
        [MethodImpl(Opt.Inline)] public static int BinarySearch<T>(this T[] collection, T item) => Array.BinarySearch(collection, item);
        [MethodImpl(Opt.Inline)] public static int BinarySearch<T>(this T[] collection, T item, IComparer<T> comparer) => Array.BinarySearch(collection, item, comparer);

        // Predicate search.
        [MethodImpl(Opt.Inline)] public static int FindIndex<T>(this T[] collection, Predicate<T> match) => Array.FindIndex(collection, match);
        [MethodImpl(Opt.Inline)] public static int FindIndex<T>(this T[] collection, int startIndex, Predicate<T> match) => Array.FindIndex(collection, startIndex, match);
        [MethodImpl(Opt.Inline)] public static int FindIndex<T>(this T[] collection, int startIndex, int count, Predicate<T> match) => Array.FindIndex(collection, startIndex, count, match);
        [MethodImpl(Opt.Inline)] public static int FindLastIndex<T>(this T[] collection, Predicate<T> match) => Array.FindLastIndex(collection, match);
        [MethodImpl(Opt.Inline)] public static int FindLastIndex<T>(this T[] collection, int startIndex, Predicate<T> match) => Array.FindLastIndex(collection, startIndex, match);
        [MethodImpl(Opt.Inline)] public static int FindLastIndex<T>(this T[] collection, int startIndex, int count, Predicate<T> match) => Array.FindLastIndex(collection, startIndex, count, match);
        [MethodImpl(Opt.Inline)] public static bool Exists<T>(this T[] collection, Predicate<T> match) => collection.FindIndex(match) != -1;
        [MethodImpl(Opt.Inline)] public static bool TrueForAll<T>(this T[] collection, Predicate<T> match) => Array.TrueForAll(collection, match);

        [MethodImpl(Opt.Inline)]
        public static T Find<T>(this T[] collection, Predicate<T> match)
        {
            int idx = collection.FindIndex(match);
            return idx != -1 ? collection[idx] : default;
        }

        [MethodImpl(Opt.Inline)]
        public static T FindLast<T>(this T[] collection, Predicate<T> match)
        {
            int idx = collection.FindLastIndex(match);
            return idx != -1 ? collection[idx] : default;
        }

        /// <summary>
        /// Returns the matching elements in an exactly sized array. Each element is read after the predicate returns,
        /// so changes the predicate makes to the source array are kept.
        /// </summary>
        public static T[] FindAll<T>(this T[] collection, Predicate<T> match)
        {
            if (collection == null)
                ThrowArgumentNull(nameof(collection));
            if (match == null)
                ThrowArgumentNull(nameof(match));

            for (int i = 0; i < collection.Length; ++i)
            {
                if (match(collection[i]))
                    return collection.FindAllFrom(i, match, 0);
            }
            return Array.Empty<T>();
        }

        // Ordering.
        [MethodImpl(Opt.Inline)] public static void Reverse<T>(this T[] collection) => Array.Reverse(collection);
        [MethodImpl(Opt.Inline)] public static void Reverse<T>(this T[] collection, int index, int count) => Array.Reverse(collection, index, count);
        [MethodImpl(Opt.Inline)] public static void Sort<T>(this T[] collection) => Array.Sort(collection);
        [MethodImpl(Opt.Inline)] public static void Sort<T>(this T[] collection, Comparison<T> comparison) => Array.Sort(collection, comparison);
        [MethodImpl(Opt.Inline)] public static void Sort<T>(this T[] collection, IComparer<T> comparer) => Array.Sort(collection, comparer);

        // Iteration, projection, and access.
        [MethodImpl(Opt.Inline)] public static void ForEach<T>(this T[] collection, Action<T> action) => Array.ForEach(collection, action);
        [MethodImpl(Opt.Inline)] public static TOutput[] ConvertAll<T, TOutput>(this T[] collection, Converter<T, TOutput> converter) => Array.ConvertAll(collection, converter);
        [MethodImpl(Opt.Inline)] public static T GetOrDefault<T>(this T[] collection, int index) => unchecked((uint)index) < (uint)collection.Length ? collection[index] : default;

        /// <summary>
        /// Copies <paramref name="count"/> elements starting at <paramref name="index"/>.
        /// A null array throws <see cref="ArgumentNullException"/> and an invalid range <see cref="ArgumentOutOfRangeException"/>.
        /// </summary>
        [MethodImpl(Opt.Inline)]
        public static T[] GetRange<T>(this T[] collection, int index, int count)
        {
            if (collection == null)
                ThrowArgumentNull(nameof(collection));

            // Unlike the range operator, the span constructor validates without overflowing index + count
            // and does not look up the element type through reflection.
            var range = new ReadOnlySpan<T>(collection, index, count);
            if (!typeof(T).IsValueType && collection.GetType() != typeof(T[]))
                return CopyCovariantRange(collection, index, count);

            return range.ToArray();
        }

        [MethodImpl(Opt.Inline)]
        public static void ForEach<T>(this T[] collection, Action<T, int> action)
        {
            if (collection == null)
                ThrowArgumentNull(nameof(collection));
            if (action == null)
                ThrowArgumentNull(nameof(action));

            for (int i = 0; i < collection.Length; ++i)
            {
                action(collection[i], i);
            }
        }

        /// <summary>
        /// A covariant array, such as a string[] typed as object[], keeps its element type, as the range operator did on CoreCLR.
        /// </summary>
        [MethodImpl(Opt.NoInline)]
        private static T[] CopyCovariantRange<T>(T[] collection, int index, int count)
        {
            var result = (T[])Array.CreateInstance(collection.GetType().GetElementType(), count);
            Array.Copy(collection, index, result, 0, count);
            return result;
        }

        /// <summary>
        /// Each full chunk owns a range of the final result. Keeping the chunks until the count is known
        /// avoids copying earlier matches into each new rental. Chunk sizes grow with the prefix and shrink with the tail.
        /// </summary>
        private static T[] FindAllFrom<T>(this T[] collection, int first, Predicate<T> match, int offset)
        {
            int remaining = collection.Length - first;
            if (remaining == 1)
            {
                var result = new T[offset + 1];
                result[offset] = collection[first];
                return result;
            }
            if (offset >= _findAllPooledMaxLength && remaining > _findAllPooledMaxLength)
                return collection.FindAllLargeTail(first, match, offset);

            // Pool buckets round up. Requesting at most half the tail avoids renting a large, mostly unused bucket.
            int capacity = Math.Min(Math.Max(_findAllInitialCapacity, offset), remaining / 2);
            var chunk = ArrayPool<T>.Shared.Rent(capacity);
            try
            {
                chunk[0] = collection[first];
                int count = 1;
                for (int i = first + 1; i < collection.Length; ++i)
                {
                    if (!match(collection[i]))
                        continue;

                    if (count == chunk.Length)
                    {
                        var result = collection.FindAllFrom(i, match, offset + count);
                        Array.Copy(chunk, 0, result, offset, count);
                        return result;
                    }
                    chunk[count++] = collection[i];
                }
                var matches = new T[offset + count];
                Array.Copy(chunk, 0, matches, offset, count);
                return matches;
            }
            finally
            {
                ArrayPool<T>.Shared.Return(chunk, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
            }
        }

        // Reserve the prefix for the full chunks. When every remaining item matches, this allocation is the result.
        private static T[] FindAllLargeTail<T>(this T[] collection, int first, Predicate<T> match, int offset)
        {
            var result = new T[offset + (collection.Length - first)];
            int count = offset;
            result[count++] = collection[first];
            for (int i = first + 1; i < collection.Length; ++i)
            {
                if (match(collection[i]))
                    result[count++] = collection[i];
            }
            Array.Resize(ref result, count);
            return result;
        }

        [MethodImpl(Opt.NoInline)]
        private static void ThrowArgumentNull(string paramName) => throw new ArgumentNullException(paramName);
    }
}
