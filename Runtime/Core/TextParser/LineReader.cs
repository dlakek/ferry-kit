using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using static FerryKit.Core.ParseHelper;

namespace FerryKit.Core
{
    /// <summary>
    /// A line reader that uses <see cref="DefaultPolicy"/>.
    /// </summary>
    public ref struct LineReader
    {
        private LineReader<DefaultPolicy> _reader;

        public readonly bool HasRemaining => _reader.HasRemaining;
        public readonly ReadOnlySpan<char> Line => _reader.Line;
        public readonly ReadOnlySpan<char> Current => _reader.Current;

        [MethodImpl(Opt.Inline)]
        public LineReader(ReadOnlySpan<char> line)
        {
            _reader = new(line, default);
        }

        [MethodImpl(Opt.Inline)] public void SkipRemaining() => _reader.SkipRemaining();
        [MethodImpl(Opt.Inline)] public ReadOnlySpan<char> ReadNext() => _reader.ReadNext();
        [MethodImpl(Opt.Inline)] public bool TryReadNext(out ReadOnlySpan<char> result) => _reader.TryReadNext(out result);

        [MethodImpl(Opt.Inline)] public T Read<T>() => _reader.Read<T>();
        [MethodImpl(Opt.Inline)] public T[] ReadArray<T>() => _reader.ReadArray<T>();
        [MethodImpl(Opt.Inline)] public List<T> ReadList<T>() => _reader.ReadList<T>();
        [MethodImpl(Opt.Inline)] public HashSet<T> ReadHashSet<T>() => _reader.ReadHashSet<T>();
        [MethodImpl(Opt.Inline)] public Dictionary<K, V> ReadDictionary<K, V>() => _reader.ReadDictionary<K, V>();
        [MethodImpl(Opt.Inline)] public (K, V) ReadPair<K, V>() => _reader.ReadPair<K, V>();

        [MethodImpl(Opt.Inline)] public bool TryRead<T>(out T result) => _reader.TryRead(out result);
        [MethodImpl(Opt.Inline)] public bool TryRead<T>(out T[] result) => _reader.TryRead(out result);
        [MethodImpl(Opt.Inline)] public bool TryRead<T>(out List<T> result) => _reader.TryRead(out result);
        [MethodImpl(Opt.Inline)] public bool TryRead<T>(out HashSet<T> result) => _reader.TryRead(out result);
        [MethodImpl(Opt.Inline)] public bool TryRead<K, V>(out Dictionary<K, V> result) => _reader.TryRead(out result);
        [MethodImpl(Opt.Inline)] public bool TryRead<K, V>(out (K, V) result) => _reader.TryRead(out result);
    }

    /// <summary>
    /// Splits one logical row into column cells according to the supplied policy.
    /// Outer quotes are removed only when the whole cell is one quoted section, so a cell such as <c>"a;b";"c;d"</c>
    /// keeps its quotes for collection parsing. Typed string reads unescape quoted cells with the policy's <see cref="QuoteEscapeMode"/>,
    /// and in <see cref="QuoteEscapeMode.Backslash"/> mode collection and pair reads of a quoted cell honor its escapes everywhere.
    /// </summary>
    public ref struct LineReader<P> where P : struct, IParsePolicy
    {
        private readonly ReadOnlySpan<char> _line;
        private readonly P _policy;

        private ReadOnlySpan<char> _current;
        private int _nextIndex;
        private bool _isExhausted;
        private bool _currentWasQuoted;

        public readonly bool HasRemaining => !_isExhausted;
        public readonly ReadOnlySpan<char> Line => _line;
        public readonly ReadOnlySpan<char> Current => _current;
        public readonly P Policy => _policy;

        [MethodImpl(Opt.Inline)]
        public LineReader(ReadOnlySpan<char> line, P policy)
        {
            _line = line;
            _policy = policy;
            _current = default;
            _nextIndex = 0;
            _isExhausted = false;
            _currentWasQuoted = false;
        }

        [MethodImpl(Opt.Inline)] public void SkipRemaining() => _isExhausted = true;
        [MethodImpl(Opt.Inline)] public ReadOnlySpan<char> ReadNext() => TryReadNext(out var result) ? result : ThrowNoColumns();

        public bool TryReadNext(out ReadOnlySpan<char> result)
        {
            if (_isExhausted)
            {
                result = default;
                return false;
            }
            var remaining = _line[_nextIndex..];
            int separatorIndex;
            // Unquoted cells keep the direct search; only a leading quote takes the path that also detects a single quoted section.
            if (remaining.IsEmpty || remaining[0] != '"')
            {
                _currentWasQuoted = false;
                separatorIndex = remaining.IndexOfUnquoted(_policy.ColSep, _policy.EscapeMode);
            }
            else
            {
                separatorIndex = remaining.IndexOfQuotedColumnEnd(_policy.ColSep, _policy.EscapeMode, out _currentWasQuoted);
            }
            ReadOnlySpan<char> cell;
            if (separatorIndex == -1)
            {
                _isExhausted = true;
                cell = remaining;
            }
            else
            {
                _nextIndex += separatorIndex + 1;
                cell = remaining[..separatorIndex];
            }
            _current = _currentWasQuoted ? cell[1..^1] : cell;
            result = _current;
            return true;
        }

        [MethodImpl(Opt.Inline)]
        public T Read<T>()
        {
            var cell = ReadNext();
            if (typeof(T) == typeof(string) && _currentWasQuoted && cell.TryGetUnescapeQuotes(_policy.EscapeMode, out T value))
                return value;

            return cell.To<T, P>(_policy);
        }

        [MethodImpl(Opt.Inline)]
        public T[] ReadArray<T>()
        {
            var cell = ReadNext();
            return HoldsBackslashEscapes(cell) ? ReadRewrittenArray<T>(cell) : cell.ToArray<T, P>(_policy);
        }

        [MethodImpl(Opt.Inline)]
        public List<T> ReadList<T>()
        {
            var cell = ReadNext();
            return HoldsBackslashEscapes(cell) ? ReadRewrittenList<T>(cell) : cell.ToList<T, P>(_policy);
        }

        [MethodImpl(Opt.Inline)]
        public HashSet<T> ReadHashSet<T>()
        {
            var cell = ReadNext();
            return HoldsBackslashEscapes(cell) ? ReadRewrittenHashSet<T>(cell) : cell.ToHashSet<T, P>(_policy);
        }

        [MethodImpl(Opt.Inline)]
        public Dictionary<K, V> ReadDictionary<K, V>()
        {
            var cell = ReadNext();
            return HoldsBackslashEscapes(cell) ? ReadRewrittenDictionary<K, V>(cell) : cell.ToDictionary<K, V, P>(_policy);
        }

        [MethodImpl(Opt.Inline)]
        public (K, V) ReadPair<K, V>()
        {
            var cell = ReadNext();
            return HoldsBackslashEscapes(cell) ? ReadRewrittenPair<K, V>(cell) : cell.ToPair<K, V, P>(_policy);
        }

        [MethodImpl(Opt.Inline)]
        public bool TryRead<T>(out T result)
        {
            if (TryReadNext(out var cell))
            {
                if (typeof(T) == typeof(string) && _currentWasQuoted && cell.TryGetUnescapeQuotes(_policy.EscapeMode, out result))
                    return true;

                return cell.TryTo(out result, _policy);
            }
            result = default;
            return false;
        }

        [MethodImpl(Opt.Inline)]
        public bool TryRead<T>(out T[] result)
        {
            result = null;
            if (!TryReadNext(out var cell))
                return false;

            return HoldsBackslashEscapes(cell) ? TryReadRewritten(cell, out result) : cell.TryToArray(out result, _policy);
        }

        [MethodImpl(Opt.Inline)]
        public bool TryRead<T>(out List<T> result)
        {
            result = null;
            if (!TryReadNext(out var cell))
                return false;

            return HoldsBackslashEscapes(cell) ? TryReadRewritten(cell, out result) : cell.TryToList(out result, _policy);
        }

        [MethodImpl(Opt.Inline)]
        public bool TryRead<T>(out HashSet<T> result)
        {
            result = null;
            if (!TryReadNext(out var cell))
                return false;

            return HoldsBackslashEscapes(cell) ? TryReadRewritten(cell, out result) : cell.TryToHashSet(out result, _policy);
        }

        [MethodImpl(Opt.Inline)]
        public bool TryRead<K, V>(out Dictionary<K, V> result)
        {
            result = null;
            if (!TryReadNext(out var cell))
                return false;

            return HoldsBackslashEscapes(cell) ? TryReadRewritten(cell, out result) : cell.TryToDictionary(out result, _policy);
        }

        [MethodImpl(Opt.Inline)]
        public bool TryRead<K, V>(out (K, V) result)
        {
            result = default;
            if (!TryReadNext(out var cell))
                return false;

            return HoldsBackslashEscapes(cell) ? TryReadRewritten(cell, out result) : cell.TryToPair(out result, _policy);
        }

        // Every quote inside a quoted backslash-mode cell is escaped, so collection and pair reads rewrite such a cell before parsing
        // when it holds escapes (see ParseHelper.RewriteBackslashElements). The mode test comes first so that the whole check
        // folds away for a constant policy of another mode, such as DefaultPolicy.
        [MethodImpl(Opt.Inline)]
        private readonly bool HoldsBackslashEscapes(ReadOnlySpan<char> cell)
            => _policy.EscapeMode == QuoteEscapeMode.Backslash && _currentWasQuoted && cell.IndexOf('\\') != -1;

        [MethodImpl(Opt.NoInline)]
        private readonly T[] ReadRewrittenArray<T>(ReadOnlySpan<char> cell)
        {
            using var rewritten = cell.RewriteBackslashElements(_policy.ArrSep);
            return rewritten.Span.ToArrayWith<T, P, BackslashElementParser<T, P>>(_policy, default);
        }

        [MethodImpl(Opt.NoInline)]
        private readonly List<T> ReadRewrittenList<T>(ReadOnlySpan<char> cell)
        {
            using var rewritten = cell.RewriteBackslashElements(_policy.ArrSep);
            return rewritten.Span.ToListWith<T, P, BackslashElementParser<T, P>>(_policy, default);
        }

        [MethodImpl(Opt.NoInline)]
        private readonly HashSet<T> ReadRewrittenHashSet<T>(ReadOnlySpan<char> cell)
        {
            using var rewritten = cell.RewriteBackslashElements(_policy.SetSep);
            return rewritten.Span.ToHashSetWith<T, P, BackslashElementParser<T, P>>(_policy, default);
        }

        [MethodImpl(Opt.NoInline)]
        private readonly Dictionary<K, V> ReadRewrittenDictionary<K, V>(ReadOnlySpan<char> cell)
        {
            using var rewritten = cell.RewriteBackslashPairs(_policy.DictSep, _policy.PairSep);
            return rewritten.Span.ToDictionaryWith<K, V, P, BackslashElementParser<K, P>, BackslashElementParser<V, P>>(_policy, default, default);
        }

        [MethodImpl(Opt.NoInline)]
        private readonly (K, V) ReadRewrittenPair<K, V>(ReadOnlySpan<char> cell)
        {
            using var rewritten = cell.RewriteBackslashPair(_policy.PairSep);
            return rewritten.Span.ToPairWith<K, V, P, BackslashElementParser<K, P>, BackslashElementParser<V, P>>(_policy, default, default);
        }

        [MethodImpl(Opt.NoInline)]
        private readonly bool TryReadRewritten<T>(ReadOnlySpan<char> cell, out T[] result)
        {
            using var rewritten = cell.RewriteBackslashElements(_policy.ArrSep);
            return rewritten.Span.TryToArrayWith(out result, _policy, default(BackslashElementParser<T, P>));
        }

        [MethodImpl(Opt.NoInline)]
        private readonly bool TryReadRewritten<T>(ReadOnlySpan<char> cell, out List<T> result)
        {
            using var rewritten = cell.RewriteBackslashElements(_policy.ArrSep);
            return rewritten.Span.TryToListWith(out result, _policy, default(BackslashElementParser<T, P>));
        }

        [MethodImpl(Opt.NoInline)]
        private readonly bool TryReadRewritten<T>(ReadOnlySpan<char> cell, out HashSet<T> result)
        {
            using var rewritten = cell.RewriteBackslashElements(_policy.SetSep);
            return rewritten.Span.TryToHashSetWith(out result, _policy, default(BackslashElementParser<T, P>));
        }

        [MethodImpl(Opt.NoInline)]
        private readonly bool TryReadRewritten<K, V>(ReadOnlySpan<char> cell, out Dictionary<K, V> result)
        {
            using var rewritten = cell.RewriteBackslashPairs(_policy.DictSep, _policy.PairSep);
            return rewritten.Span.TryToDictionaryWith(out result, _policy, default(BackslashElementParser<K, P>), default(BackslashElementParser<V, P>));
        }

        [MethodImpl(Opt.NoInline)]
        private readonly bool TryReadRewritten<K, V>(ReadOnlySpan<char> cell, out (K, V) result)
        {
            using var rewritten = cell.RewriteBackslashPair(_policy.PairSep);
            return rewritten.Span.TryToPairWith(out result, _policy, default(BackslashElementParser<K, P>), default(BackslashElementParser<V, P>));
        }

        [MethodImpl(Opt.NoInline)]
        private readonly ReadOnlySpan<char> ThrowNoColumns() => throw new InvalidOperationException("no columns remain in the current line.");
    }
}
