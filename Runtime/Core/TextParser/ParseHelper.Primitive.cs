using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    // Integer and float conversions try the plain-decimal fast paths in ParseHelper.Number.cs first and fall back to the BCL,
    // which also raises the exceptions of the throwing variants.
    public static partial class ParseHelper
    {
        private const NumberStyles _intStyles = NumberStyles.Integer;
        private const NumberStyles _floatStyles = NumberStyles.Float;

        private static readonly IFormatProvider _format = CultureInfo.InvariantCulture;

        [MethodImpl(Opt.Inline)] public static sbyte ToSByte(this ReadOnlySpan<char> span) => span.TryParseSignedFast((ulong)sbyte.MaxValue, out long value) ? (sbyte)value : sbyte.Parse(span, _intStyles, _format);
        [MethodImpl(Opt.Inline)] public static byte ToByte(this ReadOnlySpan<char> span) => span.TryParseUnsignedFast(byte.MaxValue, out ulong value) ? (byte)value : byte.Parse(span, _intStyles, _format);
        [MethodImpl(Opt.Inline)] public static short ToShort(this ReadOnlySpan<char> span) => span.TryParseSignedFast((ulong)short.MaxValue, out long value) ? (short)value : short.Parse(span, _intStyles, _format);
        [MethodImpl(Opt.Inline)] public static ushort ToUShort(this ReadOnlySpan<char> span) => span.TryParseUnsignedFast(ushort.MaxValue, out ulong value) ? (ushort)value : ushort.Parse(span, _intStyles, _format);
        [MethodImpl(Opt.Inline)] public static int ToInt(this ReadOnlySpan<char> span) => span.TryParseSignedFast(int.MaxValue, out long value) ? (int)value : int.Parse(span, _intStyles, _format);
        [MethodImpl(Opt.Inline)] public static uint ToUInt(this ReadOnlySpan<char> span) => span.TryParseUnsignedFast(uint.MaxValue, out ulong value) ? (uint)value : uint.Parse(span, _intStyles, _format);
        [MethodImpl(Opt.Inline)] public static long ToLong(this ReadOnlySpan<char> span) => span.TryParseSignedFast(long.MaxValue, out long value) ? value : long.Parse(span, _intStyles, _format);
        [MethodImpl(Opt.Inline)] public static ulong ToULong(this ReadOnlySpan<char> span) => span.TryParseUnsignedFast(ulong.MaxValue, out ulong value) ? value : ulong.Parse(span, _intStyles, _format);
        [MethodImpl(Opt.Inline)] public static float ToFloat(this ReadOnlySpan<char> span) => span.TryParseFloatFast(out float value) ? value : float.Parse(span, _floatStyles, _format);
        [MethodImpl(Opt.Inline)] public static double ToDouble(this ReadOnlySpan<char> span) => double.Parse(span, _floatStyles, _format);
        [MethodImpl(Opt.Inline)] public static bool ToBool(this ReadOnlySpan<char> span) => span.Trim().TryParseBit(out var result) ? result : bool.Parse(span);
        [MethodImpl(Opt.Inline)] public static string ToStr(this ReadOnlySpan<char> span) => span.ToStr(ParsePolicyDefaults.EscapeMode);
        [MethodImpl(Opt.Inline)] public static DateTime ToDateTime(this ReadOnlySpan<char> span) => DateTime.Parse(span, _format);

        /// <summary>
        /// Trims whitespace, then, when the value is exactly one quoted section, removes its quotes and unescapes the content
        /// with <paramref name="escapeMode"/>. Other text, such as <c>"a"x"b"</c>, keeps its quotes; in
        /// <see cref="QuoteEscapeMode.Csv"/> mode its doubled quotes are still read as one quote, because <see cref="LineReader{P}"/>
        /// hands out the content of a quoted cell, and the collection elements split from it, without unescaping them.
        /// Text made only of doubled quotes, such as <c>""</c>, is itself one quoted section and reads that way, and
        /// <see cref="QuoteEscapeMode.Backslash"/> escapes are honored only inside a quoted section.
        /// </summary>
        // Kept out of line on purpose: the string allocation dominates this call, while inlining its body into the generic
        // scalar dispatch measured about 5% slower for numeric dictionary cells on Mono.
        [MethodImpl(Opt.NoInline)]
        public static string ToStr(this ReadOnlySpan<char> span, QuoteEscapeMode escapeMode)
        {
            var trimmed = span.Trim();
            if (trimmed.IsSingleQuotedSection(escapeMode))
                return trimmed[1..^1].UnescapeQuotes(escapeMode);

            return escapeMode == QuoteEscapeMode.Csv ? trimmed.UnescapeCsvQuotes() : trimmed.ToString();
        }

        [MethodImpl(Opt.Inline)] public static bool TryToSByte(this ReadOnlySpan<char> span, out sbyte result) => span.TryParseSignedFast((ulong)sbyte.MaxValue, out long value) ? Accept((sbyte)value, out result) : sbyte.TryParse(span, _intStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToByte(this ReadOnlySpan<char> span, out byte result) => span.TryParseUnsignedFast(byte.MaxValue, out ulong value) ? Accept((byte)value, out result) : byte.TryParse(span, _intStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToShort(this ReadOnlySpan<char> span, out short result) => span.TryParseSignedFast((ulong)short.MaxValue, out long value) ? Accept((short)value, out result) : short.TryParse(span, _intStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToUShort(this ReadOnlySpan<char> span, out ushort result) => span.TryParseUnsignedFast(ushort.MaxValue, out ulong value) ? Accept((ushort)value, out result) : ushort.TryParse(span, _intStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToInt(this ReadOnlySpan<char> span, out int result) => span.TryParseSignedFast(int.MaxValue, out long value) ? Accept((int)value, out result) : int.TryParse(span, _intStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToUInt(this ReadOnlySpan<char> span, out uint result) => span.TryParseUnsignedFast(uint.MaxValue, out ulong value) ? Accept((uint)value, out result) : uint.TryParse(span, _intStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToLong(this ReadOnlySpan<char> span, out long result) => span.TryParseSignedFast(long.MaxValue, out result) || long.TryParse(span, _intStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToULong(this ReadOnlySpan<char> span, out ulong result) => span.TryParseUnsignedFast(ulong.MaxValue, out result) || ulong.TryParse(span, _intStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToFloat(this ReadOnlySpan<char> span, out float result) => span.TryParseFloatFast(out result) || float.TryParse(span, _floatStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToDouble(this ReadOnlySpan<char> span, out double result) => double.TryParse(span, _floatStyles, _format, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToBool(this ReadOnlySpan<char> span, out bool result) => span.Trim().TryParseBit(out result) || bool.TryParse(span, out result);
        [MethodImpl(Opt.Inline)] public static bool TryToStr(this ReadOnlySpan<char> span, out string result) { result = span.ToStr(); return true; }
        [MethodImpl(Opt.Inline)] public static bool TryToDateTime(this ReadOnlySpan<char> span, out DateTime result) => DateTime.TryParse(span, _format, DateTimeStyles.None, out result);

        [MethodImpl(Opt.Inline)]
        private static bool TryParseBit(this ReadOnlySpan<char> span, out bool result)
        {
            if (span.Length == 1 && span[0] is '0' or '1')
            {
                result = span[0] == '1';
                return true;
            }
            result = false;
            return false;
        }

        [MethodImpl(Opt.Inline)]
        private static bool Accept<T>(T value, out T result)
        {
            result = value;
            return true;
        }
    }
}
