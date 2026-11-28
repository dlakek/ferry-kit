using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    public static class ListHelper
    {
        /// <summary>Replaces the contents with <paramref name="count"/> copies of <paramref name="value"/>, reserving exact capacity. Negative counts leave the list empty.</summary>
        [MethodImpl(Opt.Inline)]
        public static void Assign<T>(this List<T> collection, int count, T value = default)
        {
            collection.Clear();
            if (collection.Capacity < count)
            {
                collection.Capacity = count;
            }
            for (int i = 0; i < count; ++i)
            {
                collection.Add(value);
            }
        }

        /// <summary>
        /// Replaces the contents with <paramref name="count"/> values from <paramref name="creator"/>, reserving exact capacity. Negative counts leave the list empty.
        /// A null <paramref name="creator"/> throws before the list is cleared.
        /// </summary>
        [MethodImpl(Opt.Inline)]
        public static void Assign<T>(this List<T> collection, int count, Func<T> creator)
        {
            if (creator == null)
                ThrowCreatorNull();

            collection.Clear();
            if (collection.Capacity < count)
            {
                collection.Capacity = count;
            }
            for (int i = 0; i < count; ++i)
            {
                collection.Add(creator());
            }
        }

        /// <summary>Appends <paramref name="count"/> copies of <paramref name="value"/>, growing capacity geometrically. Negative counts do nothing.</summary>
        [MethodImpl(Opt.Inline)]
        public static void Append<T>(this List<T> collection, int count, T value = default)
        {
            EnsureAppendCapacity(collection, count);
            for (int i = 0; i < count; ++i)
            {
                collection.Add(value);
            }
        }

        /// <summary>
        /// Appends <paramref name="count"/> values from <paramref name="creator"/>, growing capacity geometrically. Negative counts do nothing.
        /// A null <paramref name="creator"/> throws before capacity changes.
        /// </summary>
        [MethodImpl(Opt.Inline)]
        public static void Append<T>(this List<T> collection, int count, Func<T> creator)
        {
            if (creator == null)
                ThrowCreatorNull();

            EnsureAppendCapacity(collection, count);
            for (int i = 0; i < count; ++i)
            {
                collection.Add(creator());
            }
        }

        [MethodImpl(Opt.Inline)]
        public static void ForEach<T>(this List<T> collection, Action<T, int> action)
        {
            int len = collection.Count;
            for (int i = 0; i < len; ++i)
            {
                action(collection[i], i);
            }
        }

        // The LinkedList overloads drive the enumerator without foreach: its try/finally would stop Mono from inlining them,
        // and this enumerator's Dispose does nothing.
        [MethodImpl(Opt.Inline)]
        public static void ForEach<T>(this LinkedList<T> collection, Action<T> action)
        {
            var e = collection.GetEnumerator();
            while (e.MoveNext())
            {
                action(e.Current);
            }
        }

        [MethodImpl(Opt.Inline)]
        public static void ForEach<T>(this LinkedList<T> collection, Action<T, int> action)
        {
            var e = collection.GetEnumerator();
            for (int i = 0; e.MoveNext(); ++i)
            {
                action(e.Current, i);
            }
        }

        [MethodImpl(Opt.Inline)]
        private static void EnsureAppendCapacity<T>(List<T> collection, int appendCount)
        {
            if (appendCount <= 0)
                return;

            int capacity = collection.Capacity;
            int required = checked(collection.Count + appendCount);
            if (required <= capacity)
                return;

            collection.Capacity = Math.Max(required, capacity == 0 ? 4 : capacity > int.MaxValue / 2 ? int.MaxValue : capacity * 2);
        }

        [MethodImpl(Opt.NoInline)]
        private static void ThrowCreatorNull() => throw new ArgumentNullException("creator");
    }
}
