using System;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    // Fast paths for plain decimal numbers, which the BCL parses far more slowly on Mono and IL2CPP.
    // Each accepts only text whose BCL result it reproduces exactly and leaves everything else to the BCL:
    // whitespace, exponents, other characters, overflow, more digits, and the sign of a zero.
    // Doubles have no fast path: Mono's double parsing is not always correctly rounded, so a correctly rounded
    // result would differ from it in the last bit for a few inputs, such as 0.31003.
    public static partial class ParseHelper
    {
        // 19 decimal digits always fit in a ulong; with a sign and a decimal point, longer text cannot be accepted.
        private const int _maxFastDigits = 19;
        private const int _maxFastLength = _maxFastDigits + 2;

        // A mantissa and a power of ten that are both exact in binary32 make the binary64 quotient, rounded again to binary32,
        // the correctly rounded float (Clinger's fast path; double rounding is harmless because 53 >= 2 * 24 + 2).
        // Up to 8 fractional digits, such a decimal also lies more than 1.5 binary64 ulps from every binary32 midpoint
        // (2^-24 / 10^8 of its binade versus 1.5 * 2^-52), so a BCL whose binary64 result is off by one ulp still rounds to the same float.
        private const ulong _maxExactFloatMantissa = 1UL << 24;
        private const int _maxExactFloatScale = 8;

        private static readonly double[] _floatPowersOf10 = { 1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8 };

        [MethodImpl(Opt.Inline)]
        private static bool TryParseSignedFast(this ReadOnlySpan<char> span, ulong maxValue, out long result)
        {
            // A negative value may reach one past the positive maximum, as in int.MinValue.
            if (span.TryParseDecimal(out ulong magnitude, out _, out bool negative, allowFraction: false)
                && magnitude <= (negative ? maxValue + 1 : maxValue))
            {
                result = negative ? unchecked((long)(0UL - magnitude)) : unchecked((long)magnitude);
                return true;
            }
            result = 0;
            return false;
        }

        [MethodImpl(Opt.Inline)]
        private static bool TryParseUnsignedFast(this ReadOnlySpan<char> span, ulong maxValue, out ulong result)
        {
            // Negative text, including "-0", is left to the BCL.
            if (span.TryParseDecimal(out result, out _, out bool negative, allowFraction: false) && !negative && result <= maxValue)
                return true;

            result = 0;
            return false;
        }

        [MethodImpl(Opt.Inline)]
        private static bool TryParseFloatFast(this ReadOnlySpan<char> span, out float result)
        {
            if (span.TryParseDecimal(out ulong mantissa, out int scale, out bool negative, allowFraction: true)
                && mantissa <= _maxExactFloatMantissa && scale <= _maxExactFloatScale && (mantissa != 0 || !negative))
            {
                double value = mantissa / _floatPowersOf10[scale];
                result = (float)(negative ? -value : value);
                return true;
            }
            result = 0;
            return false;
        }

        /// <summary>
        /// Reads <c>[+-]?[0-9]+</c>, followed by <c>(\.[0-9]+)?</c> when <paramref name="allowFraction"/> is set, with at most
        /// 19 digits in total. <paramref name="scale"/> is the number of fractional digits in <paramref name="mantissa"/>.
        /// </summary>
        private static unsafe bool TryParseDecimal(this ReadOnlySpan<char> span, out ulong mantissa, out int scale, out bool negative, bool allowFraction)
        {
            mantissa = 0;
            scale = 0;
            negative = false;
            // Rejecting long text before the scan keeps it from being read twice, here and by the BCL.
            if (span.Length > _maxFastLength)
                return false;

            fixed (char* start = span)
            {
                char* current = start;
                char* end = start + span.Length;
                if (current < end && (*current == '-' || *current == '+'))
                {
                    negative = *current == '-';
                    ++current;
                }
                char* digitsStart = current;
                char* fractionStart = null;
                ulong value = 0;
                for (; current < end; ++current)
                {
                    uint digit = unchecked((uint)(*current - '0'));
                    if (digit <= 9)
                    {
                        value = unchecked(value * 10 + digit);
                        continue;
                    }
                    // One decimal point between digits; anything else is left to the BCL.
                    if (*current != '.' || !allowFraction || fractionStart != null || current == digitsStart || current + 1 == end)
                        return false;

                    fractionStart = current + 1;
                }
                long digitCount = end - digitsStart - (fractionStart != null ? 1 : 0);
                if (digitCount == 0 || digitCount > _maxFastDigits)
                    return false;

                mantissa = value;
                scale = fractionStart != null ? (int)(end - fractionStart) : 0;
                return true;
            }
        }
    }
}
