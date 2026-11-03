using System;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    /// <summary>
    /// Enumerates the tokens between separators that appear outside quoted sections.
    /// A trailing separator does not produce an empty final token, and an empty input produces no tokens.
    /// </summary>
    public ref struct UnquotedSplitter
    {
        private readonly char _separator;
        private readonly QuoteEscapeMode _escapeMode;

        private ReadOnlySpan<char> _remaining;
        private ReadOnlySpan<char> _current;

        public readonly ReadOnlySpan<char> Current
        {
            [MethodImpl(Opt.Inline)]
            get => _current;
        }

        [MethodImpl(Opt.Inline)]
        public UnquotedSplitter(ReadOnlySpan<char> span, char separator, QuoteEscapeMode escapeMode)
        {
            _separator = separator;
            _escapeMode = escapeMode;
            _remaining = span;
            _current = default;
        }

        [MethodImpl(Opt.Inline)] public readonly UnquotedSplitter GetEnumerator() => this;

        /// <summary>
        /// Counts the tokens left to enumerate without advancing this splitter.
        /// </summary>
        [MethodImpl(Opt.Inline)] public readonly int Count() => _remaining.CountUnquotedTokens(_separator, _escapeMode);

        [MethodImpl(Opt.Inline)]
        public bool MoveNext()
        {
            if (_remaining.IsEmpty)
            {
                _current = default;
                return false;
            }
            int index = _remaining.IndexOfUnquoted(_separator, _escapeMode);
            if (index == -1)
            {
                _current = _remaining;
                _remaining = default;
            }
            else
            {
                _current = _remaining[..index];
                _remaining = _remaining[(index + 1)..];
            }
            return true;
        }
    }
}
