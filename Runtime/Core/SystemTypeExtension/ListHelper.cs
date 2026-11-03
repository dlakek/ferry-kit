using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    public static class ListHelper
    {
        /// <summary>Replaces the contents with <paramref name="count"/> copies of <paramref name="value"/>, reserving exact capacity.</summary>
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

        /// <summary>Replaces the contents with <paramref name="count"/> values from <paramref name="creator"/>, reserving exact capacity.</summary>
        [MethodImpl(Opt.Inline)]
        public static void Assign<T>(this List<T> collection, int count, Func<T> creator)
        {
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

        /// <summary>Appends <paramref name="count"/> values from <paramref name="creator"/>, growing capacity geometrically. Negative counts do nothing.</summary>
        [MethodImpl(Opt.Inline)]
        public static void Append<T>(this List<T> collection, int count, Func<T> creator)
        {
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

        [MethodImpl(Opt.Inline)]
        public static void ForEach<T>(this LinkedList<T> collection, Action<T> action)
        {
            foreach (var e in collection)
            {
                action(e);
            }
        }

        [MethodImpl(Opt.Inline)]
        public static void ForEach<T>(this LinkedList<T> collection, Action<T, int> action)
        {
            int i = -1;
            foreach (var e in collection)
            {
                action(e, ++i);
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
    }
}
