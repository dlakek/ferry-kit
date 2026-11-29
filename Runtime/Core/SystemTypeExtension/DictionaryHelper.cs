using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    public static class DictionaryHelper
    {
        // The ForEach overloads drive the enumerator without foreach: its try/finally would stop Mono from inlining them,
        // and these enumerators' Dispose does nothing.
        [MethodImpl(Opt.Inline)]
        public static void ForEach<TKey, TValue>(this Dictionary<TKey, TValue> collection, Action<KeyValuePair<TKey, TValue>> action)
        {
            var e = collection.GetEnumerator();
            while (e.MoveNext())
            {
                action(e.Current);
            }
        }

        [MethodImpl(Opt.Inline)]
        public static void ForEach<TKey, TValue>(this Dictionary<TKey, TValue> collection, Action<TKey, TValue> action)
        {
            var e = collection.GetEnumerator();
            while (e.MoveNext())
            {
                var pair = e.Current;
                action(pair.Key, pair.Value);
            }
        }

        [MethodImpl(Opt.Inline)]
        public static void ForEach<TKey, TValue>(this Dictionary<TKey, TValue>.KeyCollection collection, Action<TKey> action)
        {
            var e = collection.GetEnumerator();
            while (e.MoveNext())
            {
                action(e.Current);
            }
        }

        [MethodImpl(Opt.Inline)]
        public static void ForEach<TKey, TValue>(this Dictionary<TKey, TValue>.ValueCollection collection, Action<TValue> action)
        {
            var e = collection.GetEnumerator();
            while (e.MoveNext())
            {
                action(e.Current);
            }
        }

        [MethodImpl(Opt.Inline)]
        public static TValue GetOrAdd<TKey, TValue>(this Dictionary<TKey, TValue> collection, TKey key) where TValue : new()
        {
            if (!collection.TryGetValue(key, out var value))
            {
                value = new TValue();
                collection.Add(key, value);
            }
            return value;
        }

        [MethodImpl(Opt.Inline)]
        public static TValue GetOrAdd<TKey, TValue>(this Dictionary<TKey, TValue> collection, TKey key, TValue defaultValue)
        {
            if (!collection.TryGetValue(key, out var value))
            {
                value = defaultValue;
                collection.Add(key, value);
            }
            return value;
        }

        [MethodImpl(Opt.Inline)]
        public static TValue GetOrAdd<TKey, TValue>(this Dictionary<TKey, TValue> collection, TKey key, Func<TValue> creator)
        {
            if (!collection.TryGetValue(key, out var value))
            {
                value = creator();
                collection.Add(key, value);
            }
            return value;
        }
    }
}
