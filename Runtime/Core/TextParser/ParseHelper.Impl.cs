using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    // Internal parsing implementations behind the public facade.
    // Every collection has a throwing variant and a Try variant that returns false and a null result instead.
    public static partial class ParseHelper
    {
        // Scalars.
        [MethodImpl(Opt.Inline)]
        private static T ToImpl<T, P>(this ReadOnlySpan<char> span, P policy) where P : struct, IParsePolicy
        {
            if (span.TryToImpl(policy, out T result))
                return result;

            return ThrowConversionFailed<T>(span);
        }

        [MethodImpl(Opt.Inline)]
        private static T ToImpl<T, P, TParser>(this ReadOnlySpan<char> span, P policy, TParser parser)
            where P : struct, IParsePolicy
            where TParser : struct, IParser<T, P>
            => parser.Parse(span, policy);

        [MethodImpl(Opt.Inline)]
        private static bool TryToImpl<T, P>(this ReadOnlySpan<char> span, P policy, out T result) where P : struct, IParsePolicy
        {
            if (typeof(T) == typeof(int)) return TryCast(span.TryToInt(out int vInt), vInt, out result);
            if (typeof(T) == typeof(float)) return TryCast(span.TryToFloat(out float vFloat), vFloat, out result);
            if (typeof(T) == typeof(string)) return TryCast(true, span.ToStr(policy.EscapeMode), out result);
            if (typeof(T) == typeof(bool)) return TryCast(span.TryToBool(out bool vBool), vBool, out result);
            if (typeof(T) == typeof(long)) return TryCast(span.TryToLong(out long vLong), vLong, out result);
            if (typeof(T) == typeof(double)) return TryCast(span.TryToDouble(out double vDouble), vDouble, out result);
            if (typeof(T) == typeof(uint)) return TryCast(span.TryToUInt(out uint vUInt), vUInt, out result);
            if (typeof(T) == typeof(byte)) return TryCast(span.TryToByte(out byte vByte), vByte, out result);
            if (typeof(T) == typeof(short)) return TryCast(span.TryToShort(out short vShort), vShort, out result);
            if (typeof(T) == typeof(ushort)) return TryCast(span.TryToUShort(out ushort vUShort), vUShort, out result);
            if (typeof(T) == typeof(sbyte)) return TryCast(span.TryToSByte(out sbyte vSByte), vSByte, out result);
            if (typeof(T) == typeof(ulong)) return TryCast(span.TryToULong(out ulong vULong), vULong, out result);
            if (typeof(T) == typeof(DateTime)) return TryCast(span.TryToDateTime(out var vDateTime), vDateTime, out result);
            if (TypeTraits<T>.IsEnum) return span.TryToEnumImpl(policy, out result);

            return Fail(out result);
        }

        [MethodImpl(Opt.Inline)]
        private static bool TryToImpl<T, P, TParser>(this ReadOnlySpan<char> span, P policy, TParser parser, out T result)
            where P : struct, IParsePolicy
            where TParser : struct, IParser<T, P>
            => parser.TryParse(span, policy, out result);

        // Enum flags joined with '|'. The separator is fixed rather than a policy member so custom policy structs stay source compatible;
        // sets and dictionaries of combined flags need a policy whose SetSep or DictSep is not '|' (see IParsePolicy).
        [MethodImpl(Opt.Inline)]
        private static T ToEnumImpl<T, P>(this ReadOnlySpan<char> span, P policy) where P : struct, IParsePolicy
        {
            if (span.TryToEnumImpl(policy, out T result))
                return result;

            return ThrowConversionFailed<T>(span);
        }

        private static bool TryToEnumImpl<T, P>(this ReadOnlySpan<char> span, P policy, out T result) where P : struct, IParsePolicy
        {
            // Whitespace-only text fails below as an empty token, so only empty text needs an early exit.
            result = default;
            if (span.IsEmpty)
                return false;

            // A manual loop keeps this short-token hot path cheaper than an enumerator on Mono.
            var escapeMode = policy.EscapeMode;
            bool ignoreCase = policy.IgnoreCase;
            while (!span.IsEmpty)
            {
                int index = span.IndexOfUnquoted('|', escapeMode);
                var token = index == -1 ? span : span[..index];
                if (!token.TryParseUnchecked(out T parsed, ignoreCase))
                    return Fail(out result);

                EnumHelper.AccumulateFlagUnchecked(ref result, parsed);
                if (index == -1)
                    return true;

                span = span[(index + 1)..];
            }
            return true;
        }

        // Collections.
        private static T[] ToArrayImpl<T, P, TParser>(this ReadOnlySpan<char> span, P policy, TParser parser)
            where P : struct, IParsePolicy
            where TParser : struct, IParser<T, P>
        {
            if (span.IsWhiteSpace())
                return Array.Empty<T>();

            var tokens = span.SplitUnquoted(policy.ArrSep, policy.EscapeMode);
            var result = new T[tokens.Count()];
            int written = 0;
            foreach (var token in tokens)
            {
                result[written++] = parser.Parse(token, policy);
            }
            return result;
        }

        private static bool TryToArrayImpl<T, P, TParser>(this ReadOnlySpan<char> span, P policy, TParser parser, out T[] result)
            where P : struct, IParsePolicy
            where TParser : struct, IParser<T, P>
        {
            if (span.IsWhiteSpace())
            {
                result = Array.Empty<T>();
                return true;
            }
            var tokens = span.SplitUnquoted(policy.ArrSep, policy.EscapeMode);
            var candidate = new T[tokens.Count()];
            int written = 0;
            foreach (var token in tokens)
            {
                if (!parser.TryParse(token, policy, out candidate[written++]))
                    return Fail(out result);
            }
            result = candidate;
            return true;
        }

        private static List<T> ToListImpl<T, P, TParser>(this ReadOnlySpan<char> span, P policy, TParser parser)
            where P : struct, IParsePolicy
            where TParser : struct, IParser<T, P>
        {
            if (span.IsWhiteSpace())
                return new();

            var tokens = span.SplitUnquoted(policy.ArrSep, policy.EscapeMode);
            var result = new List<T>(tokens.Count());
            foreach (var token in tokens)
            {
                result.Add(parser.Parse(token, policy));
            }
            return result;
        }

        private static bool TryToListImpl<T, P, TParser>(this ReadOnlySpan<char> span, P policy, TParser parser, out List<T> result)
            where P : struct, IParsePolicy
            where TParser : struct, IParser<T, P>
        {
            if (span.IsWhiteSpace())
            {
                result = new();
                return true;
            }
            var tokens = span.SplitUnquoted(policy.ArrSep, policy.EscapeMode);
            var candidate = new List<T>(tokens.Count());
            foreach (var token in tokens)
            {
                if (!parser.TryParse(token, policy, out var value))
                    return Fail(out result);

                candidate.Add(value);
            }
            result = candidate;
            return true;
        }

        private static HashSet<T> ToHashSetImpl<T, P, TParser>(this ReadOnlySpan<char> span, P policy, TParser parser)
            where P : struct, IParsePolicy
            where TParser : struct, IParser<T, P>
        {
            if (span.IsWhiteSpace())
                return new();

            var tokens = span.SplitUnquoted(policy.SetSep, policy.EscapeMode);
            var result = new HashSet<T>(tokens.Count());
            foreach (var token in tokens)
            {
                if (!result.Add(parser.Parse(token, policy)))
                    ThrowDuplicateItem(token);
            }
            return result;
        }

        private static bool TryToHashSetImpl<T, P, TParser>(this ReadOnlySpan<char> span, P policy, TParser parser, out HashSet<T> result)
            where P : struct, IParsePolicy
            where TParser : struct, IParser<T, P>
        {
            if (span.IsWhiteSpace())
            {
                result = new();
                return true;
            }
            var tokens = span.SplitUnquoted(policy.SetSep, policy.EscapeMode);
            var candidate = new HashSet<T>(tokens.Count());
            foreach (var token in tokens)
            {
                if (!parser.TryParse(token, policy, out var value) || !candidate.Add(value))
                    return Fail(out result);
            }
            result = candidate;
            return true;
        }

        private static Dictionary<K, V> ToDictionaryImpl<K, V, P, TKParser, TVParser>(this ReadOnlySpan<char> span, P policy, TKParser keyParser, TVParser valueParser)
            where P : struct, IParsePolicy
            where TKParser : struct, IParser<K, P>
            where TVParser : struct, IParser<V, P>
        {
            if (span.IsWhiteSpace())
                return new();

            var tokens = span.SplitUnquoted(policy.DictSep, policy.EscapeMode);
            var result = new Dictionary<K, V>(tokens.Count());
            foreach (var token in tokens)
            {
                var (key, value) = token.ToPairImpl<K, V, P, TKParser, TVParser>(policy, keyParser, valueParser);
                result.Add(key, value);
            }
            return result;
        }

        private static bool TryToDictionaryImpl<K, V, P, TKParser, TVParser>(this ReadOnlySpan<char> span, P policy, TKParser keyParser, TVParser valueParser, out Dictionary<K, V> result)
            where P : struct, IParsePolicy
            where TKParser : struct, IParser<K, P>
            where TVParser : struct, IParser<V, P>
        {
            if (span.IsWhiteSpace())
            {
                result = new();
                return true;
            }
            var tokens = span.SplitUnquoted(policy.DictSep, policy.EscapeMode);
            var candidate = new Dictionary<K, V>(tokens.Count());
            foreach (var token in tokens)
            {
                if (!token.TryToPairImpl<K, V, P, TKParser, TVParser>(policy, keyParser, valueParser, out var pair)
                    || !candidate.TryAdd(pair.Item1, pair.Item2))
                    return Fail(out result);
            }
            result = candidate;
            return true;
        }

        private static (K, V) ToPairImpl<K, V, P, TKParser, TVParser>(this ReadOnlySpan<char> span, P policy, TKParser keyParser, TVParser valueParser)
            where P : struct, IParsePolicy
            where TKParser : struct, IParser<K, P>
            where TVParser : struct, IParser<V, P>
        {
            int index = span.IndexOfUnquoted(policy.PairSep, policy.EscapeMode);
            if (index == -1)
                ThrowInvalidPair(span);

            return (keyParser.Parse(span[..index], policy), valueParser.Parse(span[(index + 1)..], policy));
        }

        private static bool TryToPairImpl<K, V, P, TKParser, TVParser>(this ReadOnlySpan<char> span, P policy, TKParser keyParser, TVParser valueParser, out (K, V) result)
            where P : struct, IParsePolicy
            where TKParser : struct, IParser<K, P>
            where TVParser : struct, IParser<V, P>
        {
            int index = span.IndexOfUnquoted(policy.PairSep, policy.EscapeMode);
            if (index == -1
                || !keyParser.TryParse(span[..index], policy, out var key)
                || !valueParser.TryParse(span[(index + 1)..], policy, out var value))
                return Fail(out result);

            result = (key, value);
            return true;
        }

        // Shared helpers.

        // Type.IsEnum is a runtime call on Mono and IL2CPP; the cached flag is a static readonly field per instantiation.
        private static class TypeTraits<T>
        {
            public static readonly bool IsEnum = typeof(T).IsEnum;
        }

        [MethodImpl(Opt.Inline)]
        private static bool TryCast<TSource, T>(bool success, TSource value, out T result)
        {
            result = success ? Unsafe.As<TSource, T>(ref value) : default;
            return success;
        }

        [MethodImpl(Opt.Inline)]
        private static bool Fail<T>(out T result)
        {
            result = default;
            return false;
        }

        [MethodImpl(Opt.NoInline)]
        private static void ThrowDuplicateItem(ReadOnlySpan<char> token)
            => throw new ArgumentException($"duplicate item. text: {token.ToString()}");

        [MethodImpl(Opt.NoInline)]
        private static void ThrowInvalidPair(ReadOnlySpan<char> span)
            => throw new FormatException($"invalid pair format. text: {span.ToString()}");

        [MethodImpl(Opt.NoInline)]
        private static T ThrowConversionFailed<T>(ReadOnlySpan<char> span)
        {
            var type = typeof(T);
            if (type.IsEnum || IsBuiltinTypeCode(Type.GetTypeCode(type)))
                throw new FormatException($"'{span.ToString()}' could not be converted to '{type}'.");

            throw new NotSupportedException($"no default parse parser for '{type}'.");
        }

        // Mirrors the scalar types dispatched by TryToImpl; enums are checked separately because they report their underlying type code.
        private static bool IsBuiltinTypeCode(TypeCode typeCode) => typeCode switch
        {
            TypeCode.Boolean or TypeCode.SByte or TypeCode.Byte or TypeCode.Int16 or TypeCode.UInt16
                or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64
                or TypeCode.Single or TypeCode.Double or TypeCode.DateTime or TypeCode.String => true,
            _ => false,
        };
    }
}
