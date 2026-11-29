using System;
using System.Collections.Generic;
using System.Globalization;
using FerryKit.Core;
using NUnit.Framework;

namespace FerryKit.Tests
{
    /// <summary>
    /// Compares the parser's fast paths with the BCL and with reference scanners on the runtime under test,
    /// so Mono and IL2CPP players validate the same results.
    /// </summary>
    public class ParserDifferentialPlayerTests
    {
        private const NumberStyles _intStyles = NumberStyles.Integer;
        private const NumberStyles _floatStyles = NumberStyles.Float;
        private static readonly CultureInfo _invariant = CultureInfo.InvariantCulture;

        [Test]
        public void IntegerParsing_MatchesBclResultsAndExceptions()
        {
            foreach (string text in IntegerCases())
            {
                var span = text.AsSpan();
                Compare(text, span.TryToSByte(out sbyte vSByte), vSByte, sbyte.TryParse(text, _intStyles, _invariant, out sbyte eSByte), eSByte);
                Compare(text, span.TryToByte(out byte vByte), vByte, byte.TryParse(text, _intStyles, _invariant, out byte eByte), eByte);
                Compare(text, span.TryToShort(out short vShort), vShort, short.TryParse(text, _intStyles, _invariant, out short eShort), eShort);
                Compare(text, span.TryToUShort(out ushort vUShort), vUShort, ushort.TryParse(text, _intStyles, _invariant, out ushort eUShort), eUShort);
                Compare(text, span.TryToInt(out int vInt), vInt, int.TryParse(text, _intStyles, _invariant, out int eInt), eInt);
                Compare(text, span.TryToUInt(out uint vUInt), vUInt, uint.TryParse(text, _intStyles, _invariant, out uint eUInt), eUInt);
                Compare(text, span.TryToLong(out long vLong), vLong, long.TryParse(text, _intStyles, _invariant, out long eLong), eLong);
                Compare(text, span.TryToULong(out ulong vULong), vULong, ulong.TryParse(text, _intStyles, _invariant, out ulong eULong), eULong);

                CompareThrowing(text, () => text.AsSpan().ToSByte(), () => sbyte.Parse(text, _intStyles, _invariant));
                CompareThrowing(text, () => text.AsSpan().ToByte(), () => byte.Parse(text, _intStyles, _invariant));
                CompareThrowing(text, () => text.AsSpan().ToShort(), () => short.Parse(text, _intStyles, _invariant));
                CompareThrowing(text, () => text.AsSpan().ToUShort(), () => ushort.Parse(text, _intStyles, _invariant));
                CompareThrowing(text, () => text.AsSpan().ToInt(), () => int.Parse(text, _intStyles, _invariant));
                CompareThrowing(text, () => text.AsSpan().ToUInt(), () => uint.Parse(text, _intStyles, _invariant));
                CompareThrowing(text, () => text.AsSpan().ToLong(), () => long.Parse(text, _intStyles, _invariant));
                CompareThrowing(text, () => text.AsSpan().ToULong(), () => ulong.Parse(text, _intStyles, _invariant));
            }
        }

        [Test]
        public void EnumNumericParsing_MatchesUnderlyingTypeParsing()
        {
            foreach (string text in IntegerCases())
            {
                // Enum parsing trims with char.IsWhiteSpace before the numeric lookup, so the reference parses the trimmed text.
                var trimmed = text.AsSpan().Trim();
                bool parsed = text.AsSpan().TryParse(out WideEnum value);
                bool expected = long.TryParse(trimmed, _intStyles, _invariant, out long number) && (number == 1 || number == long.MinValue || number == long.MaxValue);
                bool numericStart = trimmed.IsNumericStart();
                if (numericStart && parsed != expected)
                    Assert.Fail($"Enum mismatch: '{Escape(text)}', expected={expected}, actual={parsed}.");
                if (parsed && expected && (long)value != number)
                    Assert.Fail($"Enum value mismatch: '{Escape(text)}', expected={number}, actual={(long)value}.");
            }
        }

        [Test]
        public void FloatingPointParsing_MatchesBclBitForBit()
        {
            var mismatches = new FloatingPointMismatches();
            foreach (string text in FloatingPointCases())
                mismatches.Compare(text);

            // Every decimal with five significant digits and up to five fractional digits.
            for (int scale = 0; scale <= 5; ++scale)
            {
                for (ulong mantissa = 0; mantissa < 100_000; ++mantissa)
                {
                    string text = FormatDecimal(mantissa, scale);
                    mismatches.Compare(text);
                    mismatches.Compare("-" + text);
                }
            }

            // Random decimals inside and just outside the float fast path: significands up to 2^25 and up to 10 fractional digits.
            var random = new Random(20261129);
            for (int i = 0; i < 300_000; ++i)
            {
                string text = FormatDecimal((ulong)random.Next(0, 1 << 25), random.Next(0, 11));
                mismatches.Compare(random.Next(2) == 0 ? text : "-" + text);
            }

            // Random mantissas of any size, with the decimal point anywhere.
            for (int i = 0; i < 100_000; ++i)
            {
                ulong mantissa = NextULong(random) >> random.Next(0, 64);
                string digits = mantissa.ToString(_invariant);
                int point = random.Next(0, digits.Length + 1);
                string text = point == digits.Length ? digits : digits[..Math.Max(point, 1)] + "." + digits[Math.Max(point, 1)..];
                if (text.EndsWith("."))
                    text = text[..^1];
                mismatches.Compare(random.Next(2) == 0 ? text : "-" + text);
            }
            mismatches.AssertNone();
        }

        private sealed class FloatingPointMismatches
        {
            private const int _maxExamples = 8;

            private readonly List<string> _floatExamples = new();
            private readonly List<string> _doubleExamples = new();
            private int _compared;
            private int _floatCount;
            private int _doubleCount;

            public void Compare(string text)
            {
                ++_compared;
                var span = text.AsSpan();
                bool floatParsed = span.TryToFloat(out float floatValue);
                bool floatExpected = float.TryParse(text, _floatStyles, _invariant, out float floatBcl);
                if (floatParsed != floatExpected || !SameBits(floatValue, floatBcl))
                    Record(_floatExamples, ref _floatCount, $"'{Escape(text)}' expected={floatExpected}:{floatBcl:R} actual={floatParsed}:{floatValue:R}");
                else if (floatExpected && !SameBits(span.ToFloat(), floatBcl))
                    Record(_floatExamples, ref _floatCount, $"ToFloat '{Escape(text)}' expected={floatBcl:R} actual={span.ToFloat():R}");

                bool doubleParsed = span.TryToDouble(out double doubleValue);
                bool doubleExpected = double.TryParse(text, _floatStyles, _invariant, out double doubleBcl);
                if (doubleParsed != doubleExpected || !SameBits(doubleValue, doubleBcl))
                    Record(_doubleExamples, ref _doubleCount, $"'{Escape(text)}' expected={doubleExpected}:{doubleBcl:R} actual={doubleParsed}:{doubleValue:R}");
                else if (doubleExpected && !SameBits(span.ToDouble(), doubleBcl))
                    Record(_doubleExamples, ref _doubleCount, $"ToDouble '{Escape(text)}' expected={doubleBcl:R} actual={span.ToDouble():R}");
            }

            // Bit comparison tells signed zeros and NaN payloads apart, which value comparison does not.
            private static bool SameBits(float actual, float expected) => BitConverter.SingleToInt32Bits(actual) == BitConverter.SingleToInt32Bits(expected);
            private static bool SameBits(double actual, double expected) => BitConverter.DoubleToInt64Bits(actual) == BitConverter.DoubleToInt64Bits(expected);

            public void AssertNone()
            {
                TestContext.Out.WriteLine($"compared={_compared} floatMismatches={_floatCount} doubleMismatches={_doubleCount}");
                if (_floatCount + _doubleCount > 0)
                    Assert.Fail($"{_floatCount} float and {_doubleCount} double mismatches in {_compared} inputs.\n"
                        + string.Join("\n", _floatExamples) + "\n" + string.Join("\n", _doubleExamples));
            }

            private static void Record(List<string> examples, ref int count, string message)
            {
                if (++count <= _maxExamples)
                    examples.Add(message);
            }
        }

        [Test]
        public void UnquotedSearch_MatchesReferenceForEveryModeAndSeparator()
        {
            char[] separators = { ',', ';', '|', '=', '\n', 'a', '"', '\\' };
            foreach (string text in SearchCases())
            {
                foreach (QuoteEscapeMode mode in Enum.GetValues(typeof(QuoteEscapeMode)))
                {
                    foreach (char separator in separators)
                    {
                        int expected = ReferenceIndexOfUnquoted(text, separator, mode);
                        int actual = text.AsSpan().IndexOfUnquoted(separator, mode);
                        if (actual != expected)
                            Assert.Fail($"Search mismatch: '{Escape(text)}', separator='{Escape(separator.ToString())}', mode={mode}, expected={expected}, actual={actual}.");

                        var tokens = ReferenceSplit(text, separator, mode);
                        var splitter = text.AsSpan().SplitUnquoted(separator, mode);
                        int count = splitter.Count();
                        int index = 0;
                        foreach (var token in splitter)
                        {
                            if (index >= tokens.Count || token.ToString() != tokens[index])
                                Assert.Fail($"Token mismatch: '{Escape(text)}', separator='{Escape(separator.ToString())}', mode={mode}, index={index}.");
                            ++index;
                        }
                        if (index != tokens.Count || count != tokens.Count)
                            Assert.Fail($"Token count mismatch: '{Escape(text)}', separator='{Escape(separator.ToString())}', mode={mode}, expected={tokens.Count}, enumerated={index}, counted={count}.");
                    }
                }
            }
        }

        private static IEnumerable<string> SearchCases()
        {
            // Quoted sections around the length where the char-by-char scan hands over to the search,
            // with an escape, a doubled quote, or the end of the text at the boundary.
            for (int length = 0; length <= 70; ++length)
            {
                string content = new('a', length);
                yield return "\"" + content + "\",b";
                yield return "\"" + content + "\\\",\",b";
                yield return "\"" + content + "\"\",\",b";
                yield return "\"" + content + "\\";
                yield return "\"" + content;
            }

            char[] alphabet = { 'a', ',', ';', '|', '=', '"', '\\', ' ', '\n' };
            // Rare quotes make long quoted sections.
            char[] sparseAlphabet = { 'a', 'a', 'a', 'a', 'a', 'a', 'a', 'a', ',', ';', '"', '\\', '\\' };
            var random = new Random(1129);
            var buffer = new char[160];
            for (int sample = 0; sample < 60_000; ++sample)
            {
                bool sparse = sample % 6 == 0;
                char[] chars = sparse ? sparseAlphabet : alphabet;
                int length = random.Next(0, sparse ? buffer.Length + 1 : 25);
                for (int i = 0; i < length; ++i)
                    buffer[i] = chars[random.Next(chars.Length)];
                yield return new string(buffer, 0, length);
            }
        }

        private static IEnumerable<string> IntegerCases()
        {
            string[] fixedCases =
            {
                "", "+", "-", "0", "-0", "+0", "00", "007", "-007", "+007", " 1", "1 ", " -1 ", "\t2\t", "1\0", "\0", "1\0\0", "1a", "a1",
                "--1", "+-1", "-+1", "1-", "1.0", "1e3", "1,000", "0x1F", "\u0663", "\uFF11", "\u00A01",
                "127", "128", "-128", "-129", "255", "256", "-1", "32767", "32768", "-32768", "-32769", "65535", "65536",
                "2147483647", "2147483648", "-2147483648", "-2147483649", "4294967295", "4294967296",
                "9223372036854775807", "9223372036854775808", "-9223372036854775808", "-9223372036854775809",
                "18446744073709551615", "18446744073709551616", "99999999999999999999", "0000000000000000000001", "-0000000000000000000000",
            };
            foreach (string text in fixedCases)
                yield return text;

            // Text longer than any fast-path input still reaches the BCL.
            yield return new string('0', 4096) + "42";
            yield return "-" + new string('0', 4096) + "42";

            for (int length = 1; length <= 21; ++length)
            {
                string nines = new('9', length);
                yield return nines;
                yield return "-" + nines;
                yield return "+" + nines;
                yield return "1" + new string('0', length - 1);
                yield return "-1" + new string('0', length - 1);
            }

            var random = new Random(42);
            for (int i = 0; i < 20_000; ++i)
            {
                ulong value = NextULong(random) >> random.Next(0, 64);
                string digits = value.ToString(_invariant);
                if (random.Next(8) == 0)
                    digits = new string('0', random.Next(1, 4)) + digits;
                yield return random.Next(3) switch
                {
                    0 => digits,
                    1 => "-" + digits,
                    _ => "+" + digits,
                };
            }
        }

        private static IEnumerable<string> FloatingPointCases() => new[]
        {
            "0", "-0", "+0", "0.0", "-0.0", "+0.0", "00.00", "-00.000", "1", "-1", "1.5", "-1.5", "+1.5", "0.1", "0.2", "0.3", "0.7",
            "1.", ".5", "-.5", "1.5.5", "1,5", "1e5", "1E-5", "1.5e3", "NaN", "Infinity", "-Infinity", " 1.5", "1.5 ", "1.5\0", "--1",
            "16777215", "16777216", "16777217", "16777218", "1677721.7", "0.0000000001", "1.0000000001", "1.23456789012", "0.00000000000000000001",
            "9007199254740991", "9007199254740992", "9007199254740993", "900719925474099.3", "0.0000000000000000000001", "1.0000000000000000000001",
            "123456789012345678901234567890", "3.4028235E+38", "340282350000000000000000000000000000000", "1.00000005960464477539",
            "0.000000059604644775390625", "8388608.5", "8388609.5", "33554431", "33554433", "4.9406564584124654E-324", "1.7976931348623157E+308",
        };

        private static void Compare<T>(string text, bool parsed, T value, bool expected, T expectedValue) where T : struct, IEquatable<T>
        {
            if (parsed != expected || (expected && !value.Equals(expectedValue)))
                Assert.Fail($"{typeof(T).Name} mismatch: '{Escape(text)}', expected={expected}:{expectedValue}, actual={parsed}:{value}.");
        }

        private static void CompareThrowing<T>(string text, Func<T> actual, Func<T> expected) where T : struct, IEquatable<T>
        {
            Type expectedException = null;
            Type actualException = null;
            T expectedValue = default;
            T actualValue = default;
            try { expectedValue = expected(); } catch (Exception exception) { expectedException = exception.GetType(); }
            try { actualValue = actual(); } catch (Exception exception) { actualException = exception.GetType(); }
            if (expectedException != actualException || !expectedValue.Equals(actualValue))
                Assert.Fail($"{typeof(T).Name} Parse mismatch: '{Escape(text)}', expected={expectedException?.Name ?? expectedValue.ToString()}, actual={actualException?.Name ?? actualValue.ToString()}.");
        }

        // Copies of the search implementations that predate the scalar scan, kept as the reference for every mode and separator.
        private static int ReferenceIndexOfUnquoted(string text, char separator, QuoteEscapeMode mode)
        {
            var span = text.AsSpan();
            return mode switch
            {
                QuoteEscapeMode.Csv => ReferenceCsv(span, separator),
                QuoteEscapeMode.Backslash => ReferenceBackslash(span, separator),
                _ => ReferenceNoEscape(span, separator),
            };
        }

        private static int ReferenceCsv(ReadOnlySpan<char> span, char value)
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

        private static int ReferenceBackslash(ReadOnlySpan<char> span, char value)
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

        private static int ReferenceNoEscape(ReadOnlySpan<char> span, char value)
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

        private static List<string> ReferenceSplit(string text, char separator, QuoteEscapeMode mode)
        {
            var tokens = new List<string>();
            string remaining = text;
            while (remaining.Length > 0)
            {
                int index = ReferenceIndexOfUnquoted(remaining, separator, mode);
                if (index == -1)
                {
                    tokens.Add(remaining);
                    break;
                }
                tokens.Add(remaining[..index]);
                remaining = remaining[(index + 1)..];
            }
            return tokens;
        }

        // Writes mantissa / 10^scale with exactly scale fractional digits, such as "0.005" for 5 and 3.
        private static string FormatDecimal(ulong mantissa, int scale)
        {
            string digits = mantissa.ToString(_invariant);
            if (scale == 0)
                return digits;

            digits = digits.PadLeft(scale + 1, '0');
            return digits[..^scale] + "." + digits[^scale..];
        }

        private static ulong NextULong(Random random)
        {
            var bytes = new byte[8];
            random.NextBytes(bytes);
            return BitConverter.ToUInt64(bytes, 0);
        }

        private static string Escape(string text) => text.Replace("\0", "\\0").Replace("\n", "\\n").Replace("\t", "\\t");

        private enum WideEnum : long
        {
            Min = long.MinValue,
            One = 1,
            Max = long.MaxValue,
        }
    }
}
