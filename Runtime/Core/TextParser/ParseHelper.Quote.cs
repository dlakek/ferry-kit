using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    /// <summary>
    /// Selects how a quoted section escapes characters.
    /// </summary>
    public enum QuoteEscapeMode : byte
    {
        /// <summary>Every quote toggles the quoted state.</summary>
        None,
        /// <summary>A doubled quote inside a quoted section is an escaped quote, as in CSV.</summary>
        Csv,
        /// <summary>A backslash inside a quoted section escapes the next character.</summary>
        Backslash,
    }

    // Quote-aware scanning: separator search, column boundaries, splitting, counting, and unescaping.
    public static partial class ParseHelper
    {
        private const int _stackallocUnescapeLimit = 512;

        // Vector-accelerated runtimes such as CoreCLR search long cells faster with IndexOfAny, while Mono and IL2CPP
        // scan cells of any length faster with the scalar loop. Short cells favor the scalar loop on every runtime.
        private static readonly int _scalarCountMaxLength = Vector.IsHardwareAccelerated ? 64 : int.MaxValue;

        [MethodImpl(Opt.Inline)]
        public static UnquotedSplitter SplitUnquoted(this ReadOnlySpan<char> span, char separator, QuoteEscapeMode escapeMode = QuoteEscapeMode.None)
            => new(span, separator, escapeMode);

        [MethodImpl(Opt.Inline)]
        public static int IndexOfUnquoted(this ReadOnlySpan<char> span, char value, QuoteEscapeMode escapeMode = QuoteEscapeMode.None) => escapeMode switch
        {
            QuoteEscapeMode.Csv => span.IndexOfUnquotedCsv(value),
            QuoteEscapeMode.Backslash => span.IndexOfUnquotedBackslash(value),
            _ => span.IndexOfUnquotedNoEscape(value),
        };

        /// <summary>
        /// Finds the first unquoted <paramref name="value"/> at or after <paramref name="startIndex"/>.
        /// The quote state is still tracked from the beginning of <paramref name="span"/>.
        /// </summary>
        [MethodImpl(Opt.Inline)]
        public static int IndexOfUnquoted(this ReadOnlySpan<char> span, char value, int startIndex, QuoteEscapeMode escapeMode = QuoteEscapeMode.None)
        {
            if (startIndex < 0 || startIndex >= span.Length)
                return -1;

            int offset = 0;
            while (true)
            {
                int index = span[offset..].IndexOfUnquoted(value, escapeMode);
                if (index == -1)
                    return -1;

                index += offset;
                if (index >= startIndex)
                    return index;

                offset = index + 1;
            }
        }

        /// <summary>
        /// Counts the elements of a separated cell. Unlike <see cref="UnquotedSplitter.Count"/>, an empty cell counts as one element.
        /// </summary>
        [MethodImpl(Opt.Inline)]
        public static int CountElements(this ReadOnlySpan<char> span, char separator, QuoteEscapeMode escapeMode)
            => span.IsEmpty ? 1 : span.CountUnquotedTokens(separator, escapeMode);

        [MethodImpl(Opt.Inline)]
        public static bool TryGetUnescapeCsvQuotes<T>(this ReadOnlySpan<char> cell, out T result)
            => cell.TryGetUnescapeQuotes(QuoteEscapeMode.Csv, out result);

        /// <summary>
        /// Unescapes quoted-section content with <paramref name="escapeMode"/> when <typeparamref name="T"/> is <see cref="string"/>.
        /// </summary>
        [MethodImpl(Opt.Inline)]
        internal static bool TryGetUnescapeQuotes<T>(this ReadOnlySpan<char> cell, QuoteEscapeMode escapeMode, out T result)
        {
            if (typeof(T) == typeof(string))
            {
                var value = cell.UnescapeQuotes(escapeMode);
                result = Unsafe.As<string, T>(ref value);
                return true;
            }
            result = default;
            return false;
        }

        /// <summary>
        /// Unescapes the content of a quoted section; <see cref="QuoteEscapeMode.None"/> keeps it unchanged.
        /// </summary>
        [MethodImpl(Opt.Inline)]
        internal static string UnescapeQuotes(this ReadOnlySpan<char> span, QuoteEscapeMode escapeMode) => escapeMode switch
        {
            QuoteEscapeMode.Csv => span.UnescapeCsvQuotes(),
            QuoteEscapeMode.Backslash => span.UnescapeBackslashes(),
            _ => span.ToString(),
        };

        /// <summary>
        /// For a column that starts with a quote, finds the separator that ends it, as
        /// <see cref="IndexOfUnquoted(ReadOnlySpan{char}, char, QuoteEscapeMode)"/> does, and reports whether the whole column
        /// is one quoted section. The closing quote is resolved in the same scan, so quoted cells are not searched again
        /// and <c>"a;b";"c;d"</c> keeps its inner quotes. Callers check the leading quote themselves so that unquoted
        /// columns keep calling the unquoted search directly.
        /// </summary>
        internal static int IndexOfQuotedColumnEnd(this ReadOnlySpan<char> span, char separator, QuoteEscapeMode escapeMode, out bool isSingleQuoted)
        {
            // Quote separators, and backslash separators in backslash mode, keep the established search rules,
            // so the resulting cell is checked separately.
            if (separator == '"' || (separator == '\\' && escapeMode == QuoteEscapeMode.Backslash))
            {
                int separatorIndex = span.IndexOfUnquoted(separator, escapeMode);
                isSingleQuoted = (separatorIndex == -1 ? span : span[..separatorIndex]).IsSingleQuotedSection(escapeMode);
                return separatorIndex;
            }
            int closingIndex = span.IndexOfClosingQuote(escapeMode);
            int next = closingIndex + 1;
            if (closingIndex == -1 || next == span.Length)
            {
                // A section that closes at the end, or never closes, runs to the end of the line, matching the unquoted search.
                isSingleQuoted = closingIndex != -1;
                return -1;
            }
            if (span[next] == separator)
            {
                isSingleQuoted = true;
                return next;
            }
            // Text follows the closing quote, so the column holds more than one section; resume the search outside quotes.
            isSingleQuoted = false;
            int index = span[next..].IndexOfUnquoted(separator, escapeMode);
            return index == -1 ? -1 : next + index;
        }

        /// <summary>
        /// Whether <paramref name="span"/> is exactly one quoted section: its opening quote closes at the last character.
        /// The boundary check rejects most other text before the closing quote is searched.
        /// </summary>
        [MethodImpl(Opt.Inline)]
        internal static bool IsSingleQuotedSection(this ReadOnlySpan<char> span, QuoteEscapeMode escapeMode)
            => span.IsInQuotes() && span.IndexOfClosingQuote(escapeMode) == span.Length - 1;

        /// <summary>
        /// Finds the quote that closes the section opened at index 0, or -1 when the section is unterminated.
        /// Follows the same quoted-state transitions as <see cref="IndexOfUnquoted(ReadOnlySpan{char}, char, QuoteEscapeMode)"/>.
        /// </summary>
        private static int IndexOfClosingQuote(this ReadOnlySpan<char> span, QuoteEscapeMode escapeMode)
        {
            bool backslash = escapeMode == QuoteEscapeMode.Backslash;
            bool csv = escapeMode == QuoteEscapeMode.Csv;
            int length = span.Length;
            int offset = 1;
            while (offset < length)
            {
                var slice = span[offset..];
                int index = backslash ? slice.IndexOfAny('"', '\\') : slice.IndexOf('"');
                if (index == -1)
                    return -1;

                offset += index;
                // A backslash escape, or a CSV doubled quote, stays inside the section.
                if (span[offset] == '\\' || (csv && offset + 1 < length && span[offset + 1] == '"'))
                {
                    offset += 2;
                    continue;
                }
                return offset;
            }
            return -1;
        }

        /// <summary>
        /// Counts the tokens <see cref="UnquotedSplitter"/> would produce in one scalar pass.
        /// Tracking the quote state inline avoids a search call per token, which dominates short collection cells,
        /// and the pointer loop avoids per-character bounds checks on Mono and IL2CPP.
        /// </summary>
        internal static unsafe int CountUnquotedTokens(this ReadOnlySpan<char> span, char separator, QuoteEscapeMode escapeMode)
        {
            // Quote and backslash separators keep the search-based rules used by IndexOfUnquoted.
            if (separator is '"' or '\\' || span.Length > _scalarCountMaxLength)
                return span.CountUnquotedTokensBySearch(separator, escapeMode);

            if (span.IsEmpty)
                return 0;

            // Toggling on every quote also covers CSV doubled quotes, which leave the state unchanged.
            bool skipEscapedChar = escapeMode == QuoteEscapeMode.Backslash;
            bool inQuotes = false;
            int separatorCount = 0;
            fixed (char* start = span)
            {
                char* end = start + span.Length;
                char* lastSeparator = null;
                for (char* current = start; current < end; ++current)
                {
                    char value = *current;
                    if (value == '"')
                    {
                        inQuotes = !inQuotes;
                    }
                    else if (!inQuotes)
                    {
                        if (value == separator)
                        {
                            ++separatorCount;
                            lastSeparator = current;
                        }
                    }
                    else if (skipEscapedChar && value == '\\')
                    {
                        ++current;
                    }
                }
                // A trailing separator does not start another token.
                return lastSeparator == end - 1 ? separatorCount : separatorCount + 1;
            }
        }

        private static int CountUnquotedTokensBySearch(this ReadOnlySpan<char> span, char separator, QuoteEscapeMode escapeMode)
        {
            int count = 0;
            while (!span.IsEmpty)
            {
                ++count;
                int index = span.IndexOfUnquoted(separator, escapeMode);
                if (index == -1)
                    break;

                span = span[(index + 1)..];
            }
            return count;
        }

        private static int IndexOfUnquotedCsv(this ReadOnlySpan<char> span, char value)
        {
            int offset = 0;
            int length = span.Length;
            while (offset < length)
            {
                int index = span[offset..].IndexOfAny('"', value);
                if (index == -1)
                    return -1;

                offset += index;
                if (span[offset++] == value)
                    return offset - 1;

                // Inside quotes: a doubled quote stays quoted, any other closing quote resumes the outer search.
                while (offset < length)
                {
                    index = span[offset..].IndexOf('"');
                    if (index == -1)
                        return -1;

                    offset += index + 1;
                    if (offset >= length)
                        return -1;

                    char next = span[offset++];
                    if (next == '"')
                        continue;

                    if (next == value)
                        return offset - 1;

                    break;
                }
            }
            return -1;
        }

        private static int IndexOfUnquotedBackslash(this ReadOnlySpan<char> span, char value)
        {
            bool inQuotes = false;
            int offset = 0;
            int length = span.Length;
            while (true)
            {
                var slice = span[offset..];
                int index = inQuotes ? slice.IndexOfAny('"', '\\') : slice.IndexOfAny('"', value);
                if (index == -1)
                    return -1;

                char character = slice[index];
                if (character == '\\')
                {
                    offset += index + 2;
                    if (offset >= length)
                        return -1;

                    continue;
                }
                if (character != '"')
                    return offset + index;

                inQuotes = !inQuotes;
                offset += index + 1;
            }
        }

        private static int IndexOfUnquotedNoEscape(this ReadOnlySpan<char> span, char value)
        {
            bool inQuotes = false;
            int offset = 0;
            while (true)
            {
                var slice = span[offset..];
                int index = inQuotes ? slice.IndexOf('"') : slice.IndexOfAny('"', value);
                if (index == -1)
                    return -1;

                if (slice[index] != '"')
                    return offset + index;

                inQuotes = !inQuotes;
                offset += index + 1;
            }
        }

        private static string UnescapeCsvQuotes(this ReadOnlySpan<char> span)
        {
            int escapedQuoteCount = span.CountEscapedCsvQuotes();
            if (escapedQuoteCount == 0)
                return span.ToString();

            int resultLength = span.Length - escapedQuoteCount;
            if (resultLength <= _stackallocUnescapeLimit)
            {
                Span<char> buffer = stackalloc char[resultLength];
                span.UnescapeCsvQuotesTo(buffer);
                return buffer.ToString();
            }
            var rented = ArrayPool<char>.Shared.Rent(resultLength);
            try
            {
                var buffer = rented.AsSpan(0, resultLength);
                span.UnescapeCsvQuotesTo(buffer);
                return buffer.ToString();
            }
            finally
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }

        [MethodImpl(Opt.Inline)]
        private static int CountEscapedCsvQuotes(this ReadOnlySpan<char> span)
        {
            int count = 0;
            int offset = 0;
            while (offset + 1 < span.Length)
            {
                int index = span[offset..].IndexOf('"');
                if (index == -1)
                    break;

                offset += index + 1;
                if (offset < span.Length && span[offset] == '"')
                {
                    ++count;
                    ++offset;
                }
            }
            return count;
        }

        [MethodImpl(Opt.Inline)]
        private static void UnescapeCsvQuotesTo(this ReadOnlySpan<char> source, Span<char> destination)
        {
            int written = 0;
            for (int i = 0; i < source.Length; ++i)
            {
                char value = source[i];
                destination[written++] = value;
                if (value == '"' && i + 1 < source.Length && source[i + 1] == '"')
                {
                    ++i;
                }
            }
        }

        /// <summary>
        /// Drops each escaping backslash and keeps the character after it. The result is never longer than the input,
        /// so it is written in one pass into a buffer of the input length.
        /// </summary>
        private static string UnescapeBackslashes(this ReadOnlySpan<char> span)
        {
            span.TryDecodeBackslashes(default(DefaultPolicy), out string result);
            return result;
        }

        private static bool TryDecodeBackslashes<T, P>(this ReadOnlySpan<char> span, P policy, out T result) where P : struct, IParsePolicy
        {
            int firstBackslash = span.IndexOf('\\');
            if (firstBackslash == -1)
                return TryParseDecoded(span, policy, out result);

            if (span.Length <= _stackallocUnescapeLimit)
            {
                Span<char> buffer = stackalloc char[span.Length];
                int length = span.UnescapeBackslashesTo(buffer, firstBackslash);
                return TryParseDecoded(buffer[..length], policy, out result);
            }
            var rented = ArrayPool<char>.Shared.Rent(span.Length);
            try
            {
                int length = span.UnescapeBackslashesTo(rented, firstBackslash);
                return TryParseDecoded(rented.AsSpan(0, length), policy, out result);
            }
            finally
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }

        private static bool TryParseDecoded<T, P>(ReadOnlySpan<char> decoded, P policy, out T result) where P : struct, IParsePolicy
        {
            if (typeof(T) == typeof(string))
                return TryCast(true, decoded.ToString(), out result);

            return decoded.TryToImpl(policy, out result);
        }

        /// <summary>
        /// Returns the written length. A trailing backslash has nothing to escape and is kept.
        /// </summary>
        [MethodImpl(Opt.Inline)]
        private static int UnescapeBackslashesTo(this ReadOnlySpan<char> source, Span<char> destination, int firstBackslash)
        {
            source[..firstBackslash].CopyTo(destination);
            int written = firstBackslash;
            for (int i = firstBackslash; i < source.Length; ++i)
            {
                char value = source[i];
                if (value == '\\' && i + 1 < source.Length)
                {
                    value = source[++i];
                }
                destination[written++] = value;
            }
            return written;
        }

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
