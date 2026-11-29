using System;
using System.Buffers;

namespace FerryKit.Core
{
    public static partial class ParseHelper
    {
        // Backslash-mode collection cells. Inside a quoted backslash-mode cell every quote is escaped, so its elements carry
        // no quotes of their own. Such content is rewritten for the regular collection parsers: separators are found with escapes
        // honored everywhere, and each element that holds an escape is trimmed and wrapped in quotes, which keeps the escape
        // until the parser unescapes the element value. Elements without escapes are copied unchanged.

        internal readonly struct BackslashElementParser<T, P> : IParser<T, P> where P : struct, IParsePolicy
        {
            public T Parse(ReadOnlySpan<char> span, P policy)
                => TryParse(span, policy, out T result) ? result : ThrowConversionFailed<T>(span);

            public bool TryParse(ReadOnlySpan<char> span, P policy, out T result)
                => span.IsSingleQuotedSection(QuoteEscapeMode.Backslash)
                    ? span[1..^1].TryDecodeBackslashes(policy, out result)
                    : span.TryToImpl(policy, out result);
        }

        internal static BackslashCollectionCell RewriteBackslashElements(this ReadOnlySpan<char> content, char separator)
            => new(content, separator, hasSeparator: true, default, hasPairs: false);

        internal static BackslashCollectionCell RewriteBackslashPairs(this ReadOnlySpan<char> content, char separator, char pairSeparator)
            => new(content, separator, hasSeparator: true, pairSeparator, hasPairs: true);

        internal static BackslashCollectionCell RewriteBackslashPair(this ReadOnlySpan<char> content, char pairSeparator)
            => new(content, default, hasSeparator: false, pairSeparator, hasPairs: true);

        /// <summary>
        /// Writes the rewritten content and returns its length, which never exceeds twice the content length:
        /// every wrapped part adds two quotes and holds at least one two-character escape.
        /// </summary>
        internal static int WriteBackslashCollection(this ReadOnlySpan<char> content, char separator, bool hasSeparator, char pairSeparator, bool hasPairs, Span<char> destination)
        {
            int written = 0;
            while (true)
            {
                int end = hasSeparator ? content.IndexOfEscapedSeparator(separator) : -1;
                var element = end == -1 ? content : content[..end];
                written += hasPairs
                    ? element.WriteBackslashPair(pairSeparator, destination[written..])
                    : element.WriteBackslashElement(destination[written..]);
                if (end == -1)
                    return written;

                destination[written++] = separator;
                content = content[(end + 1)..];
            }
        }

        private static int WriteBackslashPair(this ReadOnlySpan<char> element, char pairSeparator, Span<char> destination)
        {
            // Like the pair parser, only the first separator splits; the value keeps any later one.
            int split = element.IndexOfEscapedSeparator(pairSeparator);
            if (split == -1)
                return element.WriteBackslashElement(destination);

            int written = element[..split].WriteBackslashElement(destination);
            destination[written++] = pairSeparator;
            return written + element[(split + 1)..].WriteBackslashElement(destination[written..]);
        }

        private static int WriteBackslashElement(this ReadOnlySpan<char> element, Span<char> destination)
        {
            if (element.IndexOf('\\') == -1)
            {
                element.CopyTo(destination);
                return element.Length;
            }
            // Trim as the string parser would, but keep trailing whitespace that an escape protects.
            var trimmed = element.TrimStart();
            int length = trimmed.Length;
            while (length > 0 && char.IsWhiteSpace(trimmed[length - 1]) && !trimmed.IsEscapedAt(length - 1))
            {
                --length;
            }
            destination[0] = '"';
            trimmed[..length].CopyTo(destination[1..]);
            destination[length + 1] = '"';
            return length + 2;
        }

        /// <summary>
        /// Finds the first <paramref name="separator"/> that no backslash escapes, honoring escapes everywhere.
        /// </summary>
        private static int IndexOfEscapedSeparator(this ReadOnlySpan<char> span, char separator)
        {
            // As in IndexOfUnquoted, a backslash separator never splits in backslash mode; each backslash stays an escape.
            if (separator == '\\')
                return -1;

            for (int i = 0; i < span.Length; ++i)
            {
                char value = span[i];
                if (value == separator)
                    return i;

                if (value == '\\')
                {
                    ++i;
                }
            }
            return -1;
        }

        /// <summary>
        /// A character is escaped when an odd run of backslashes precedes it.
        /// </summary>
        private static bool IsEscapedAt(this ReadOnlySpan<char> span, int index)
        {
            int backslashes = 0;
            for (int i = index - 1; i >= 0 && span[i] == '\\'; --i)
            {
                ++backslashes;
            }
            return (backslashes & 1) == 1;
        }
    }

    /// <summary>
    /// A quoted backslash-mode collection cell rewritten into a pooled buffer for the regular collection parsers.
    /// Dispose returns the buffer to the pool.
    /// </summary>
    internal ref struct BackslashCollectionCell
    {
        private char[] _rented;

        public ReadOnlySpan<char> Span { get; }

        public BackslashCollectionCell(ReadOnlySpan<char> content, char separator, bool hasSeparator, char pairSeparator, bool hasPairs)
        {
            _rented = ArrayPool<char>.Shared.Rent(content.Length * 2 + 2);
            int length = content.WriteBackslashCollection(separator, hasSeparator, pairSeparator, hasPairs, _rented);
            Span = new ReadOnlySpan<char>(_rented, 0, length);
        }

        public void Dispose()
        {
            if (_rented == null)
                return;

            ArrayPool<char>.Shared.Return(_rented);
            _rented = null;
        }
    }
}
