using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    public static class HashSetHelper
    {
        // The enumerator is driven without foreach: its try/finally would stop Mono from inlining, and this enumerator's Dispose does nothing.
        [MethodImpl(Opt.Inline)]
        public static void ForEach<T>(this HashSet<T> collection, Action<T> action)
        {
            var e = collection.GetEnumerator();
            while (e.MoveNext())
            {
                action(e.Current);
            }
        }
    }
}
