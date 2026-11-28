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
        // The pool keeps every buffer returned to it, so FindAll stages at most this many matches in pooled storage.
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
                    return collection.FindAllFrom(i, match);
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
        /// Stages matches in a pooled buffer that doubles as needed, so a sparse match in a large array does not allocate
        /// storage sized to the remaining input. Past <see cref="_findAllPooledMaxLength"/> matches the staging buffer is
        /// allocated at the remaining size instead of rented, as the list sized to the remaining input used to be, so a single
        /// large call neither allocates more than before nor leaves a large buffer in the pool.
        /// </summary>
        private static T[] FindAllFrom<T>(this T[] collection, int first, Predicate<T> match)
        {
            var pool = ArrayPool<T>.Shared;
            bool clearOnReturn = RuntimeHelpers.IsReferenceOrContainsReferences<T>();
            int remaining = collection.Length - first;
            var pooled = pool.Rent(Math.Min(remaining, _findAllInitialCapacity));
            var buffer = pooled;
            try
            {
                int count = 0;
                buffer[count++] = collection[first];
                for (int i = first + 1; i < collection.Length; ++i)
                {
                    if (!match(collection[i]))
                        continue;

                    if (count == buffer.Length)
                    {
                        // An allocated buffer holds every remaining element, so it never grows again; until then the buffer is pooled.
                        bool allocate = count > _findAllPooledMaxLength / 2;
                        var grown = allocate ? new T[remaining] : pool.Rent(Math.Min(count * 2, remaining));
                        Array.Copy(buffer, grown, count);
                        pool.Return(pooled, clearOnReturn);
                        pooled = allocate ? null : grown;
                        buffer = grown;
                    }
                    buffer[count++] = collection[i];
                }
                if (pooled == null && count == buffer.Length)
                    return buffer;

                var result = new T[count];
                Array.Copy(buffer, result, count);
                return result;
            }
            finally
            {
                if (pooled != null)
                    pool.Return(pooled, clearOnReturn);
            }
        }

        [MethodImpl(Opt.NoInline)]
        private static void ThrowArgumentNull(string paramName) => throw new ArgumentNullException(paramName);
    }
}
