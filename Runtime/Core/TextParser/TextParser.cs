using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    /// <summary>
    /// A general-purpose parser primarily used for CSV parsing, but implemented to be able to parse other forms of text as well.
    /// Whitespace-only lines are skipped, and every row must consume all of its columns.
    /// </summary>
    public static class TextParser
    {
        private const int _defaultInitialCapacity = 4;
        private const int _capacitySampleLength = 4096;
        private const int _maximumEstimatedCapacity = 1024;
        private const string _trailingColumnMessage = "unexpected trailing column.";

        // The default-policy and explicit-policy row loops stay separate on purpose:
        // routing both through a shared adapter measured slower on Mono.

        /// <summary>
        /// Parses every row and throws a <see cref="FormatException"/> naming the failed line and cell.
        /// Null or whitespace-only <paramref name="text"/> is an empty table and returns an empty list,
        /// whereas <c>TryParse</c> reports it as a failure because it has no row to describe.
        /// </summary>
        public static List<T> Parse<T>(this string text, int reserveLine = 0, bool skipFirstLine = false)
            where T : IParsable, new()
        {
            if (string.IsNullOrWhiteSpace(text))
                return new();

            var result = new List<T>(GetInitialCapacity(text, reserveLine, ParsePolicyDefaults.EscapeMode));
            var lines = CreateLineSplitter<DefaultPolicy>(text, default, skipFirstLine);
            var reader = new LineReader(default);
            ReadOnlySpan<char> line = default;
            try
            {
                while (lines.MoveNext())
                {
                    line = lines.Current;
                    if (line.IsWhiteSpace())
                        continue;

                    var data = new T();
                    reader = new(line);
                    data.Parse(ref reader);
                    if (reader.HasRemaining)
                        ThrowTrailingColumn();

                    result.Add(data);
                }
            }
            catch (Exception ex)
            {
                throw CreateFormatException(line, reader.Current, ex);
            }
            return result;
        }

        /// <inheritdoc cref="Parse{T}(string, int, bool)"/>
        public static List<T> Parse<T, P>(this string text, P policy, int reserveLine = 0, bool skipFirstLine = false)
            where T : IParsable<P>, new()
            where P : struct, IParsePolicy
        {
            if (string.IsNullOrWhiteSpace(text))
                return new();

            var result = new List<T>(GetInitialCapacity(text, reserveLine, policy.EscapeMode));
            var lines = CreateLineSplitter(text, policy, skipFirstLine);
            var reader = new LineReader<P>(default, policy);
            ReadOnlySpan<char> line = default;
            try
            {
                while (lines.MoveNext())
                {
                    line = lines.Current;
                    if (line.IsWhiteSpace())
                        continue;

                    var data = new T();
                    reader = new(line, policy);
                    data.Parse(ref reader);
                    if (reader.HasRemaining)
                        ThrowTrailingColumn();

                    result.Add(data);
                }
            }
            catch (Exception ex)
            {
                throw CreateFormatException(line, reader.Current, ex);
            }
            return result;
        }

        /// <summary>
        /// Parses every row into a new list, returning <see langword="false"/> with a <paramref name="reason"/> on the first failure.
        /// Unlike <c>Parse</c>, null or whitespace-only <paramref name="text"/> fails with a reason instead of returning an empty list.
        /// </summary>
        public static bool TryParse<T>(this string text, out List<T> result, out string reason, int reserveLine = 0, bool skipFirstLine = false)
            where T : ITryParsable, new()
        {
            result = new();
            return text.TryParse(result, out reason, reserveLine, skipFirstLine);
        }

        /// <inheritdoc cref="TryParse{T}(string, out List{T}, out string, int, bool)"/>
        public static bool TryParse<T, P>(this string text, P policy, out List<T> result, out string reason, int reserveLine = 0, bool skipFirstLine = false)
            where T : ITryParsable<P>, new()
            where P : struct, IParsePolicy
        {
            result = new();
            return text.TryParse(policy, result, out reason, reserveLine, skipFirstLine);
        }

        /// <summary>
        /// Parses rows into <paramref name="result"/>. Existing rows are cleared first unless <paramref name="revertOnFailure"/> is set,
        /// in which case they are replaced on success and kept unchanged on failure.
        /// Null or whitespace-only <paramref name="text"/> fails with a reason and leaves <paramref name="result"/> unchanged.
        /// </summary>
        public static bool TryParse<T>(this string text, List<T> result, out string reason, int reserveLine = 0, bool skipFirstLine = false, bool revertOnFailure = false)
            where T : ITryParsable, new()
        {
            if (!text.TryPrepareResult(result, reserveLine, revertOnFailure, ParsePolicyDefaults.EscapeMode, out int originalCount, out reason))
                return false;

            var lines = CreateLineSplitter<DefaultPolicy>(text, default, skipFirstLine);
            if (!revertOnFailure)
                return lines.TryParseLines(result, out reason);

            bool success = false;
            try
            {
                success = lines.TryParseLines(result, out reason);
            }
            finally
            {
                result.CompleteRevertibleParse(originalCount, success);
            }
            return success;
        }

        /// <inheritdoc cref="TryParse{T}(string, List{T}, out string, int, bool, bool)"/>
        public static bool TryParse<T, P>(this string text, P policy, List<T> result, out string reason, int reserveLine = 0, bool skipFirstLine = false, bool revertOnFailure = false)
            where T : ITryParsable<P>, new()
            where P : struct, IParsePolicy
        {
            if (!text.TryPrepareResult(result, reserveLine, revertOnFailure, policy.EscapeMode, out int originalCount, out reason))
                return false;

            var lines = CreateLineSplitter(text, policy, skipFirstLine);
            if (!revertOnFailure)
                return lines.TryParseLines(policy, result, out reason);

            bool success = false;
            try
            {
                success = lines.TryParseLines(policy, result, out reason);
            }
            finally
            {
                result.CompleteRevertibleParse(originalCount, success);
            }
            return success;
        }

        private static bool TryParseLines<T>(this ref LineSplitter<DefaultPolicy> lines, List<T> result, out string reason)
            where T : ITryParsable, new()
        {
            var reader = new LineReader(default);
            foreach (var line in lines)
            {
                if (line.IsWhiteSpace())
                    continue;

                reader = new(line);
                var data = new T();
                bool parsed = data.TryParse(ref reader);
                if (parsed && !reader.HasRemaining)
                {
                    result.Add(data);
                    continue;
                }
                reason = parsed ? CreateTrailingColumnReason(line, reader.Current) : CreateFailureReason(line, reader.Current);
                return false;
            }
            reason = null;
            return true;
        }

        private static bool TryParseLines<T, P>(this ref LineSplitter<P> lines, P policy, List<T> result, out string reason)
            where T : ITryParsable<P>, new()
            where P : struct, IParsePolicy
        {
            var reader = new LineReader<P>(default, policy);
            foreach (var line in lines)
            {
                if (line.IsWhiteSpace())
                    continue;

                reader = new(line, policy);
                var data = new T();
                bool parsed = data.TryParse(ref reader);
                if (parsed && !reader.HasRemaining)
                {
                    result.Add(data);
                    continue;
                }
                reason = parsed ? CreateTrailingColumnReason(line, reader.Current) : CreateFailureReason(line, reader.Current);
                return false;
            }
            reason = null;
            return true;
        }

        [MethodImpl(Opt.Inline)]
        private static LineSplitter<P> CreateLineSplitter<P>(string text, P policy, bool skipFirstLine) where P : struct, IParsePolicy
        {
            var lines = new LineSplitter<P>(text, policy);
            if (skipFirstLine)
            {
                lines.MoveNext();
            }
            return lines;
        }

        private static bool TryPrepareResult<T>(this string text, List<T> result, int reserveLine, bool revertOnFailure, QuoteEscapeMode escapeMode, out int originalCount, out string reason)
        {
            if (result == null)
                throw new ArgumentNullException(nameof(result));

            if (string.IsNullOrWhiteSpace(text))
            {
                originalCount = 0;
                reason = "input text is null or empty";
                return false;
            }
            if (revertOnFailure)
            {
                originalCount = result.Count;
            }
            else
            {
                originalCount = 0;
                result.Clear();
            }
            int requiredCapacity = checked(originalCount + GetInitialCapacity(text, reserveLine, escapeMode));
            if (result.Capacity < requiredCapacity)
            {
                result.Capacity = requiredCapacity;
            }
            reason = null;
            return true;
        }

        /// <summary>
        /// Keeps only the newly parsed rows on success, or only the original rows on failure.
        /// </summary>
        private static void CompleteRevertibleParse<T>(this List<T> result, int originalCount, bool success)
        {
            if (success)
            {
                if (originalCount > 0)
                {
                    result.RemoveRange(0, originalCount);
                }
                return;
            }
            int appendedCount = result.Count - originalCount;
            if (appendedCount > 0)
            {
                result.RemoveRange(originalCount, appendedCount);
            }
        }

        [MethodImpl(Opt.Inline)]
        private static int GetInitialCapacity(string text, int reserveLine, QuoteEscapeMode escapeMode)
        {
            if (reserveLine < 0)
                throw new ArgumentOutOfRangeException(nameof(reserveLine));

            return reserveLine > 0 ? reserveLine : EstimateInitialCapacity(text, escapeMode);
        }

        /// <summary>
        /// Extrapolates the row count from the line breaks in a bounded prefix of <paramref name="text"/>.
        /// </summary>
        private static int EstimateInitialCapacity(string text, QuoteEscapeMode escapeMode)
        {
            int sampleLength = text.Length < _capacitySampleLength ? text.Length : _capacitySampleLength;
            var sample = text.AsSpan(0, sampleLength);
            int lineBreakCount = 0;
            while (!sample.IsEmpty)
            {
                int index = sample.IndexOfUnquoted('\n', escapeMode);
                if (index < 0)
                    break;

                ++lineBreakCount;
                sample = sample[(index + 1)..];
            }
            if (lineBreakCount == 0)
                return _defaultInitialCapacity;

            long estimatedCapacity = sampleLength == text.Length
                ? lineBreakCount + 1
                : ((long)text.Length * lineBreakCount + sampleLength - 1) / sampleLength + 1;
            if (estimatedCapacity <= _defaultInitialCapacity)
                return _defaultInitialCapacity;

            return estimatedCapacity < _maximumEstimatedCapacity
                ? (int)estimatedCapacity
                : _maximumEstimatedCapacity;
        }

        private static string CreateFailureReason(ReadOnlySpan<char> line, ReadOnlySpan<char> cell)
            => $"parse failed. line: {line.ToString()}, cell: {cell.ToString()}";

        // Matches the message Parse reports for the same row, where the cell is the last one the row consumed.
        private static string CreateTrailingColumnReason(ReadOnlySpan<char> line, ReadOnlySpan<char> cell)
            => $"{CreateFailureReason(line, cell)}, reason: {_trailingColumnMessage}";

        private static FormatException CreateFormatException(ReadOnlySpan<char> line, ReadOnlySpan<char> cell, Exception exception)
            => new($"{CreateFailureReason(line, cell)}, reason: {exception.Message}", exception);

        [MethodImpl(Opt.NoInline)]
        private static void ThrowTrailingColumn() => throw new FormatException(_trailingColumnMessage);
    }
}
