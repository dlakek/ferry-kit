using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FerryKit.Core.Tests.Functional
{
    public class TextParserTests
    {
        [Flags] private enum Options : byte { None = 0, A = 1, B = 2 }

        [Test]
        public void BooleanParsing_RejectsEveryNonBitSingleCharacterWithoutThrowing()
        {
            for (int code = char.MinValue; code <= char.MaxValue; ++code)
            {
                string text = ((char)code).ToString();
                bool success = text.AsSpan().TryToBool(out bool value);
                if (success != (code == '0' || code == '1') || value != (code == '1'))
                    Assert.Fail($"Unexpected boolean parse for character U+{code:X4}.");
            }
            Assert.Throws<FormatException>(() => "/".AsSpan().ToBool());
        }

        [Test]
        public void PrimitiveAndCompositeParsing_CoversSuccessEmptyAndFailurePaths()
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Assert.Throws<FormatException>(() => "".AsSpan().ToInt());
                Assert.That("255".AsSpan().ToByte(), Is.EqualTo(byte.MaxValue));
                Assert.That("-128".AsSpan().ToSByte(), Is.EqualTo(sbyte.MinValue));
                Assert.That("-32768".AsSpan().ToShort(), Is.EqualTo(short.MinValue));
                Assert.That("65535".AsSpan().ToUShort(), Is.EqualTo(ushort.MaxValue));
                Assert.That("4294967295".AsSpan().ToUInt(), Is.EqualTo(uint.MaxValue));
                Assert.That("18446744073709551615".AsSpan().ToULong(), Is.EqualTo(ulong.MaxValue));
                Assert.Throws<OverflowException>(() => "256".AsSpan().ToByte());
                Assert.That("-2".AsSpan().ToLong(), Is.EqualTo(-2L));
                Assert.That("1.5".AsSpan().ToFloat(), Is.EqualTo(1.5f));
                Assert.That("2.5".AsSpan().TryToDouble(out double d) && d == 2.5, Is.True);
                Assert.That("255".AsSpan().TryToByte(out byte byteValue) && byteValue == byte.MaxValue, Is.True);
                Assert.That("-128".AsSpan().TryToSByte(out sbyte sbyteValue) && sbyteValue == sbyte.MinValue, Is.True);
                Assert.That("-32768".AsSpan().TryToShort(out short shortValue) && shortValue == short.MinValue, Is.True);
                Assert.That("65535".AsSpan().TryToUShort(out ushort ushortValue) && ushortValue == ushort.MaxValue, Is.True);
                Assert.That("4294967295".AsSpan().TryToUInt(out uint uintValue) && uintValue == uint.MaxValue, Is.True);
                Assert.That("18446744073709551615".AsSpan().TryToULong(out ulong ulongValue) && ulongValue == ulong.MaxValue, Is.True);
                Assert.That("256".AsSpan().TryToByte(out _), Is.False);
                Assert.That("07/17/2026".AsSpan().ToDateTime(), Is.EqualTo(new DateTime(2026, 7, 17)));
                Assert.That("\"a\"\"b\"".AsSpan().ToStr(), Is.EqualTo("a\"b"));
                Assert.That("1".AsSpan().ToBool(), Is.True);
                Assert.That("0".AsSpan().TryToBool(out bool bit) && !bit, Is.True);
                Assert.That("bad".AsSpan().TryToInt(out _), Is.False);
                Assert.Throws<FormatException>(() => "bad".AsSpan().ToInt());
                Assert.That("value".AsSpan().TryTo<Guid>(out _), Is.False);
                Assert.Throws<NotSupportedException>(() => "value".AsSpan().To<Guid>());
            }
            finally { CultureInfo.CurrentCulture = original; }

            CollectionAssert.AreEqual(new[] { 1, 2 }, "1;2;".AsSpan().ToArray<int>());
            CollectionAssert.AreEqual(new[] { 1, 2 }, "1;2;".AsSpan().ToList<int>());
            var exactList = "1;2;3;4;5".AsSpan().ToList<int>();
            Assert.That(exactList.Capacity, Is.EqualTo(exactList.Count));
            Assert.That("1;2;3;4;5".AsSpan().TryToList(out List<int> exactTryList), Is.True);
            Assert.That(exactTryList.Capacity, Is.EqualTo(exactTryList.Count));
            var quotedList = "\"a;b\";c".AsSpan().ToList<string>();
            Assert.That(quotedList, Is.EqualTo(new[] { "a;b", "c" }));
            Assert.That(quotedList.Capacity, Is.EqualTo(quotedList.Count));
            Assert.That("1;bad".AsSpan().TryToArray(out int[] failedArray), Is.False);
            Assert.That(failedArray, Is.Null);
            Assert.That("1|2|".AsSpan().ToHashSet<int>().SetEquals(new[] { 1, 2 }), Is.True);
            Assert.Throws<ArgumentException>(() => "1|1".AsSpan().ToHashSet<int>());
            Assert.That("1|1".AsSpan().TryToHashSet(out HashSet<int> failedSet), Is.False);
            Assert.That(failedSet, Is.Null);
            CollectionAssert.AreEquivalent(new Dictionary<int, string> { [1] = "a", [2] = "b" }, "1=a|2=b|".AsSpan().ToDictionary<int, string>());
            Assert.That("1=a|1=b".AsSpan().TryToDictionary(out Dictionary<int, string> failedDictionary), Is.False);
            Assert.That(failedDictionary, Is.Null);
            Assert.That("3=value".AsSpan().ToPair<int, string>(), Is.EqualTo((3, "value")));
            Assert.That("invalid".AsSpan().TryToPair<int, int>(out _), Is.False);
            Assert.Throws<FormatException>(() => "invalid".AsSpan().ToPair<int, int>());
            Assert.That("A|B|".AsSpan().ToEnum<Options>(), Is.EqualTo(Options.A | Options.B));
        }

        [Test]
        public void EnumFlagParsing_FailureReturnsDefaultValue()
        {
            Assert.That("A|bad".AsSpan().TryToEnum(out Options failed), Is.False);
            Assert.That(failed, Is.EqualTo(Options.None));
            Assert.That("A||B".AsSpan().TryTo(out failed), Is.False);
            Assert.That(failed, Is.EqualTo(Options.None));
            Assert.That("B|A".AsSpan().TryToEnum(out Options parsed), Is.True);
            Assert.That(parsed, Is.EqualTo(Options.A | Options.B));
        }

        [Test]
        public void CustomPolicyLineSplitterAndReader_RespectQuotedSeparatorsAndLineEndings()
        {
            var policy = new CustomPolicy(colSep: '\t', arrSep: '/', ignoreCase: true, escapeMode: QuoteEscapeMode.Csv);
            var splitter = new LineSplitter<CustomPolicy>("a\t\"b\nc\"\r\nd\te", policy);
            Assert.That(splitter.MoveNext(), Is.True);
            Assert.That(splitter.Current.ToString(), Is.EqualTo("a\t\"b\nc\""));
            var reader = new LineReader<CustomPolicy>(splitter.Current, policy);
            Assert.That(reader.Read<string>(), Is.EqualTo("a"));
            Assert.That(reader.Read<string>(), Is.EqualTo("b\nc"));
            Assert.That(reader.TryReadNext(out _), Is.False);
            Assert.That(splitter.MoveNext(), Is.True);
            Assert.That(splitter.Current.ToString(), Is.EqualTo("d\te"));
            Assert.That(splitter.MoveNext(), Is.False);

            Assert.That("a/b".AsSpan().ToList<string, CustomPolicy>(policy), Is.EqualTo(new[] { "a", "b" }));
            Assert.That("a".AsSpan().To<Options, CustomPolicy>(policy), Is.EqualTo(Options.A));
        }

        [Test]
        public void CustomPolicy_DefaultAndConstructor_ExposeDocumentedSettings()
        {
            var defaults = CustomPolicy.Default;
            var zeroInitialized = new CustomPolicy();
            var policy = new CustomPolicy(colSep: '\t', ignoreCase: true);

            Assert.That(zeroInitialized.ColSep, Is.EqualTo('\0'));
            Assert.That(zeroInitialized.ArrSep, Is.EqualTo('\0'));
            Assert.That(zeroInitialized.EscapeMode, Is.EqualTo(QuoteEscapeMode.None));

            Assert.That(defaults.ColSep, Is.EqualTo(ParsePolicyDefaults.ColumnSeparator));
            Assert.That(defaults.ArrSep, Is.EqualTo(ParsePolicyDefaults.ArraySeparator));
            Assert.That(defaults.SetSep, Is.EqualTo(ParsePolicyDefaults.SetSeparator));
            Assert.That(defaults.DictSep, Is.EqualTo(ParsePolicyDefaults.DictionarySeparator));
            Assert.That(defaults.PairSep, Is.EqualTo(ParsePolicyDefaults.PairSeparator));
            Assert.That(defaults.IgnoreCase, Is.EqualTo(ParsePolicyDefaults.IgnoreCase));
            Assert.That(defaults.EscapeMode, Is.EqualTo(ParsePolicyDefaults.EscapeMode));

            Assert.That(policy.ColSep, Is.EqualTo('\t'));
            Assert.That(policy.ArrSep, Is.EqualTo(ParsePolicyDefaults.ArraySeparator));
            Assert.That(policy.SetSep, Is.EqualTo(ParsePolicyDefaults.SetSeparator));
            Assert.That(policy.DictSep, Is.EqualTo(ParsePolicyDefaults.DictionarySeparator));
            Assert.That(policy.PairSep, Is.EqualTo(ParsePolicyDefaults.PairSeparator));
            Assert.That(policy.IgnoreCase, Is.True);
            Assert.That(policy.EscapeMode, Is.EqualTo(ParsePolicyDefaults.EscapeMode));
        }

        [Test]
        public void LineReader_DistinguishesMissingEmptyAndTrailingColumns()
        {
            var reader = new LineReader("1,,tail");
            Assert.That(reader.TryRead(out int id), Is.True);
            Assert.That(id, Is.EqualTo(1));
            Assert.That(reader.TryRead(out string empty), Is.True);
            Assert.That(empty, Is.Empty);
            Assert.That(reader.HasRemaining, Is.True);
            reader.SkipRemaining();
            Assert.That(reader.HasRemaining, Is.False);
            Assert.That(reader.TryRead(out string _), Is.False);

            Assert.That(TextParser.TryParse<TryRow>("1", out _, out _), Is.False);
            Assert.That(TextParser.TryParse<TryRow>("1,ok,extra", out _, out _), Is.False);
            Assert.That(TextParser.TryParse<TryRow>("1,", out var rows, out string reason), Is.True, reason);
            Assert.That(rows[0].Name, Is.Empty);

            var collections = new LineReader(",");
            Assert.That(collections.TryRead(out List<int> emptyList), Is.True);
            Assert.That(emptyList, Is.Empty);
            Assert.That(collections.TryRead(out int[] emptyArray), Is.True);
            Assert.That(emptyArray, Is.Empty);
            Assert.That(collections.TryRead(out List<int> missingList), Is.False);
            Assert.That(missingList, Is.Null);

            var scalar = new LineReader(ReadOnlySpan<char>.Empty);
            Assert.That(scalar.TryRead(out int _), Is.False);

            var quotedStrings = new LineReader("\" a \",\" b \"");
            Assert.That(quotedStrings.TryRead<string>(out string firstQuoted), Is.True);
            Assert.That(firstQuoted, Is.EqualTo(" a "));
            Assert.That(quotedStrings.Read<string>(), Is.EqualTo(" b "));

            var unquotedString = new LineReader(" a ");
            Assert.That(unquotedString.TryRead(out string trimmed), Is.True);
            Assert.That(trimmed, Is.EqualTo("a"));
        }

        [Test]
        public void StringParsing_UnescapesLongQuotedValues()
        {
            string prefix = new('a', 600);
            string input = $"\"{prefix}\"\"b\"";

            Assert.That(input.AsSpan().ToStr(), Is.EqualTo($"{prefix}\"b"));

            string backslashInput = $"\"{prefix}\\\"b\"";
            Assert.That(backslashInput.AsSpan().ToStr(QuoteEscapeMode.Backslash), Is.EqualTo($"{prefix}\"b"));
        }

        [Test]
        public void LineReader_KeepsQuotesOfCellsWithSeveralQuotedSections()
        {
            var reader = new LineReader("1,\"a;b\";\"c;d\",\"k1\"=\"v1\"|\"k2\"=\"v2\",2");
            Assert.That(reader.Read<int>(), Is.EqualTo(1));
            Assert.That(reader.ReadList<string>(), Is.EqualTo(new[] { "a;b", "c;d" }));
            CollectionAssert.AreEquivalent(new Dictionary<string, string> { ["k1"] = "v1", ["k2"] = "v2" }, reader.ReadDictionary<string, string>());
            Assert.That(reader.Read<int>(), Is.EqualTo(2));
            Assert.That(reader.HasRemaining, Is.False);

            var tried = new LineReader("\"a;b\";\"c;d\",\"k1\"=\"v1\"|\"k2\"=\"v2\"");
            Assert.That(tried.TryRead(out List<string> list), Is.True);
            Assert.That(list, Is.EqualTo(new[] { "a;b", "c;d" }));
            Assert.That(tried.TryRead(out Dictionary<string, string> dictionary), Is.True);
            Assert.That(dictionary["k2"], Is.EqualTo("v2"));

            // A cell that is one quoted section is still unwrapped, including the last cell of a line.
            var single = new LineReader("\"a;b\",\"x\"\"y\",\"a\"x\"b\"");
            Assert.That(single.ReadList<string>(), Is.EqualTo(new[] { "a", "b" }));
            Assert.That(single.Read<string>(), Is.EqualTo("x\"y"));
            Assert.That(single.TryReadNext(out var raw), Is.True);
            Assert.That(raw.ToString(), Is.EqualTo("\"a\"x\"b\""));
            // String reads follow the same rule, so a cell of several sections keeps its quotes.
            Assert.That(new LineReader("\"a\"x\"b\"").Read<string>(), Is.EqualTo("\"a\"x\"b\""));
        }

        [Test]
        public void LineReader_MatchesScalarReferenceCellBoundariesAndQuoteRemoval()
        {
            char[] alphabet = { 'a', ',', '"', '\\' };
            for (int length = 0, combinations = 1; length <= 6; ++length, combinations *= alphabet.Length)
            {
                var buffer = new char[length];
                for (int code = 0; code < combinations; ++code)
                {
                    int value = code;
                    for (int i = 0; i < length; ++i, value /= alphabet.Length)
                        buffer[i] = alphabet[value % alphabet.Length];
                    string text = new(buffer);
                    foreach (QuoteEscapeMode mode in Enum.GetValues(typeof(QuoteEscapeMode)))
                    {
                        var reader = new LineReader<CustomPolicy>(text, new CustomPolicy(escapeMode: mode));
                        for (int begin = 0; ; )
                        {
                            int end = ReferenceColumnEnd(text, begin, mode);
                            string cell = end == -1 ? text[begin..] : text[begin..end];
                            bool singleQuoted = IsReferenceSingleQuoted(cell, mode);
                            string expected = singleQuoted ? cell[1..^1] : cell;
                            if (!reader.TryReadNext(out var actual) || actual.ToString() != expected)
                                Assert.Fail($"Cell mismatch: {text}, mode={mode}, begin={begin}, expected={expected}, actual={actual.ToString()}.");
                            string expectedString = singleQuoted ? ReferenceUnescape(expected, mode)
                                : mode == QuoteEscapeMode.Csv ? cell.Replace("\"\"", "\"") : cell;
                            string actualString = cell.AsSpan().ToStr(mode);
                            if (actualString != expectedString)
                                Assert.Fail($"String mismatch: {cell}, mode={mode}, expected={expectedString}, actual={actualString}.");
                            if (end == -1)
                                break;
                            begin = end + 1;
                        }
                        if (reader.TryReadNext(out _))
                            Assert.Fail($"Unexpected extra cell: {text}, mode={mode}.");
                    }
                }
            }
        }

        [Test]
        public void StringReads_UnescapeQuotedCellsWithPolicyEscapeMode()
        {
            var backslash = new CustomPolicy(escapeMode: QuoteEscapeMode.Backslash);
            var reader = new LineReader<CustomPolicy>("\"a\\\"b\\\\c\",\"x\\,y\",p\\q", backslash);
            Assert.That(reader.Read<string>(), Is.EqualTo("a\"b\\c"));
            Assert.That(reader.TryRead(out string escapedSeparator), Is.True);
            Assert.That(escapedSeparator, Is.EqualTo("x,y"));
            Assert.That(reader.Read<string>(), Is.EqualTo("p\\q"));
            Assert.That("\"a\\\"b\";c".AsSpan().ToList<string, CustomPolicy>(backslash), Is.EqualTo(new[] { "a\"b", "c" }));

            var none = new CustomPolicy(escapeMode: QuoteEscapeMode.None);
            var noneReader = new LineReader<CustomPolicy>("\"a,b\",\"a\\b\",\"a\"\"b\"", none);
            Assert.That(noneReader.Read<string>(), Is.EqualTo("a,b"));
            Assert.That(noneReader.Read<string>(), Is.EqualTo("a\\b"));
            // Without escapes, "a""b" is two adjacent sections rather than one, so it is kept as written.
            Assert.That(noneReader.TryRead(out string kept), Is.True);
            Assert.That(kept, Is.EqualTo("\"a\"\"b\""));

            var csvReader = new LineReader("\"a\"\"b\",a\"\"b");
            Assert.That(csvReader.Read<string>(), Is.EqualTo("a\"b"));
            Assert.That(csvReader.Read<string>(), Is.EqualTo("a\"b"));

            Assert.That("a\"\"b".AsSpan().ToStr(), Is.EqualTo("a\"b"));
            Assert.That(" \"a\"\"b\" ".AsSpan().ToStr(), Is.EqualTo("a\"b"));
            Assert.That("\"a\"\"b\"".AsSpan().ToStr(QuoteEscapeMode.None), Is.EqualTo("\"a\"\"b\""));
            // The final quote is escaped, so the section never closes and the text is kept.
            Assert.That("\"a\\\"b\\\"".AsSpan().ToStr(QuoteEscapeMode.Backslash), Is.EqualTo("\"a\\\"b\\\""));
            Assert.That("\"a\\\\\"".AsSpan().ToStr(QuoteEscapeMode.Backslash), Is.EqualTo("a\\"));
        }

        [Test]
        public void QuotedCellContent_KeepsCsvEscapesForCollectionsPairsAndManualReads()
        {
            // A quoted cell is handed out without unescaping, so its elements still read "" as one quote.
            var reader = new LineReader("1,\"say \"\"hi\"\";bye\",\"k=a\"\"b\",\"a\"\"b\"");
            Assert.That(reader.Read<int>(), Is.EqualTo(1));
            Assert.That(reader.ReadList<string>(), Is.EqualTo(new[] { "say \"hi\"", "bye" }));
            Assert.That(reader.ReadPair<string, string>(), Is.EqualTo(("k", "a\"b")));
            Assert.That(reader.TryReadNext(out var cell), Is.True);
            Assert.That(cell.ToString(), Is.EqualTo("a\"\"b"));
            Assert.That(cell.ToStr(), Is.EqualTo("a\"b"));
        }

        [Test]
        public void QuoteAndBackslashColumnSeparators_StillUnwrapSingleQuotedCells()
        {
            // These separators keep the established search rules, which never split this line, so the whole line is one cell.
            var backslash = new LineReader<CustomPolicy>("\"5\"", new CustomPolicy(colSep: '\\', escapeMode: QuoteEscapeMode.Backslash));
            Assert.That(backslash.Read<int>(), Is.EqualTo(5));

            var quote = new LineReader<CustomPolicy>("\"5\"", new CustomPolicy(colSep: '"', escapeMode: QuoteEscapeMode.None));
            Assert.That(quote.Read<int>(), Is.EqualTo(5));
        }

        [Test]
        public void BackslashCollectionSeparators_KeepEscapesInOneElement()
        {
            // A backslash separator never splits in backslash mode, so a quoted cell is one element, decoded as a string cell is.
            var policy = new CustomPolicy(arrSep: '\\', dictSep: '\\', escapeMode: QuoteEscapeMode.Backslash);
            const string cell = "\"x\\\"y\\\\z\"";
            var reader = new LineReader<CustomPolicy>(cell + "," + cell + ",\"k=a\\\"b\"", policy);
            Assert.That(reader.ReadList<string>(), Is.EqualTo(new[] { "x\"y\\z" }));
            Assert.That(reader.Read<string>(), Is.EqualTo("x\"y\\z"));
            var dictionary = reader.ReadDictionary<string, string>();
            Assert.That(dictionary.Count, Is.EqualTo(1));
            Assert.That(dictionary["k"], Is.EqualTo("a\"b"));
        }

        [Test]
        public void BackslashQuotedCollectionCells_HonorEscapesInEveryElement()
        {
            var policy = new CustomPolicy(escapeMode: QuoteEscapeMode.Backslash);
            var reader = new LineReader<CustomPolicy>("\"x\\\"y;z\",\"a\\;b;c\",\"C:\\\\dir;D:\\\\x\",p\\q;r,\"1;2\"", policy);
            Assert.That(reader.ReadList<string>(), Is.EqualTo(new[] { "x\"y", "z" }));
            Assert.That(reader.ReadArray<string>(), Is.EqualTo(new[] { "a;b", "c" }));
            Assert.That(reader.TryRead(out List<string> paths), Is.True);
            Assert.That(paths, Is.EqualTo(new[] { "C:\\dir", "D:\\x" }));
            // Unquoted cells keep their backslashes, and cells without escapes parse as before.
            Assert.That(reader.ReadList<string>(), Is.EqualTo(new[] { "p\\q", "r" }));
            Assert.That(reader.ReadList<int>(), Is.EqualTo(new[] { 1, 2 }));

            var pairs = new LineReader<CustomPolicy>("\"k\\\"1=v\\=1|k2=v2\",\"a\\|b|c\",\"k=a\\\"b\",\"k=a\\\"b\"", policy);
            var dictionary = pairs.ReadDictionary<string, string>();
            Assert.That(dictionary.Count, Is.EqualTo(2));
            Assert.That(dictionary["k\"1"], Is.EqualTo("v=1"));
            Assert.That(dictionary["k2"], Is.EqualTo("v2"));
            Assert.That(pairs.TryRead(out HashSet<string> set), Is.True);
            Assert.That(set.SetEquals(new[] { "a|b", "c" }), Is.True);
            Assert.That(pairs.ReadPair<string, string>(), Is.EqualTo(("k", "a\"b")));
            Assert.That(pairs.TryRead(out (string, string) pair), Is.True);
            Assert.That(pair, Is.EqualTo(("k", "a\"b")));

            // Elements are trimmed like other string elements, except whitespace that an escape keeps.
            var spaced = new LineReader<CustomPolicy>("\" a\\\"b ; c ;d\\ \"", policy);
            Assert.That(spaced.ReadList<string>(), Is.EqualTo(new[] { "a\"b", "c", "d " }));
        }

        [Test]
        public void BackslashQuotedCells_DecodeBeforeConvertingTypedElements()
        {
            var policy = new CustomPolicy(arrSep: '.', setSep: '.', dictSep: '.', escapeMode: QuoteEscapeMode.Backslash);
            const string numbers = "\"1\\.5.2\"";
            var reader = new LineReader<CustomPolicy>(numbers + "," + numbers + "," + numbers, policy);
            Assert.That(reader.TryRead(out List<float> list), Is.True);
            Assert.That(list, Is.EqualTo(new[] { 1.5f, 2f }));
            Assert.That(reader.ReadArray<float>(), Is.EqualTo(list));
            Assert.That(reader.ReadHashSet<float>().SetEquals(list), Is.True);

            var pairs = new LineReader<CustomPolicy>("\"1\\.5=2\\.25.3=4\",\"key\\=name=\\1\"", policy);
            Assert.That(pairs.TryRead(out Dictionary<float, float> dictionary), Is.True);
            CollectionAssert.AreEquivalent(new Dictionary<float, float> { [1.5f] = 2.25f, [3f] = 4f }, dictionary);
            Assert.That(pairs.ReadPair<string, bool>(), Is.EqualTo(("key=name", true)));

            var padded = new LineReader<CustomPolicy>("\"" + new string('0', 600) + "\\1.2\"", policy);
            Assert.That(padded.ReadList<int>(), Is.EqualTo(new[] { 1, 2 }));
            const string invalid = "\"1\\.5.\\x\"";
            var failed = new LineReader<CustomPolicy>(invalid, policy);
            Assert.That(failed.TryRead(out float[] values), Is.False);
            Assert.That(values, Is.Null);
            Assert.Throws<FormatException>(() => new LineReader<CustomPolicy>(invalid, policy).ReadList<float>());
        }

        [Test]
        public void BackslashQuotedListCells_MatchReferenceDecoding()
        {
            var policy = new CustomPolicy(escapeMode: QuoteEscapeMode.Backslash);
            string[] pieces = { "a", " ", ";", "\\;", "\\\"", "\\\\", "\\ " };
            var builder = new System.Text.StringBuilder();
            for (int length = 0, combinations = 1; length <= 4; ++length, combinations *= pieces.Length)
            {
                for (int code = 0; code < combinations; ++code)
                {
                    builder.Clear();
                    for (int i = 0, value = code; i < length; ++i, value /= pieces.Length)
                        builder.Append(pieces[value % pieces.Length]);
                    string content = builder.ToString();
                    string line = "\"" + content + "\"";
                    var expected = ReferenceBackslashList(content);

                    var reader = new LineReader<CustomPolicy>(line, policy);
                    var actual = reader.ReadList<string>();
                    var tryReader = new LineReader<CustomPolicy>(line, policy);
                    bool tried = tryReader.TryRead(out List<string> triedList);
                    if (!actual.SequenceEqual(expected) || !tried || !triedList.SequenceEqual(expected))
                        Assert.Fail($"List mismatch: {line}, expected=[{string.Join("|", expected)}], actual=[{string.Join("|", actual)}].");
                }
            }
        }

        [Test]
        public void EnumPolicyOverloads_HonorIgnoreCase()
        {
            var ignoreCase = new CustomPolicy(ignoreCase: true);
            Assert.That("a|b".AsSpan().ToEnum<Options, CustomPolicy>(ignoreCase), Is.EqualTo(Options.A | Options.B));
            Assert.That("b".AsSpan().TryToEnum(out Options parsed, ignoreCase), Is.True);
            Assert.That(parsed, Is.EqualTo(Options.B));
            Assert.That("b".AsSpan().TryToEnum(out Options _, CustomPolicy.Default), Is.False);
            Assert.Throws<FormatException>(() => "b".AsSpan().ToEnum<Options, CustomPolicy>(CustomPolicy.Default));
        }

        private static List<string> ReferenceBackslashList(string content)
        {
            if (content.IndexOf('\\') == -1 && string.IsNullOrWhiteSpace(content))
                return new List<string>();

            var elements = new List<List<(char Value, bool Escaped)>> { new() };
            for (int i = 0; i < content.Length; ++i)
            {
                char value = content[i];
                if (value == '\\' && i + 1 < content.Length)
                    elements[^1].Add((content[++i], true));
                else if (value == ';')
                    elements.Add(new());
                else
                    elements[^1].Add((value, false));
            }
            // A trailing separator does not start another element.
            if (elements.Count > 1 && elements[^1].Count == 0)
                elements.RemoveAt(elements.Count - 1);

            var result = new List<string>();
            foreach (var element in elements)
            {
                int start = 0;
                int end = element.Count;
                while (start < end && !element[start].Escaped && char.IsWhiteSpace(element[start].Value))
                    ++start;
                while (end > start && !element[end - 1].Escaped && char.IsWhiteSpace(element[end - 1].Value))
                    --end;
                var text = new System.Text.StringBuilder();
                for (int i = start; i < end; ++i)
                    text.Append(element[i].Value);
                result.Add(text.ToString());
            }
            return result;
        }

        [Test]
        public void FlagSets_UseNonPipeSetSeparatorForCombinedFlags()
        {
            // Enum flags always use '|', so the default set separator splits combined flags into separate elements.
            Assert.That("A|B".AsSpan().ToHashSet<Options>().SetEquals(new[] { Options.A, Options.B }), Is.True);
            var policy = new CustomPolicy(setSep: '/', dictSep: '/');
            Assert.That("A|B/B".AsSpan().ToHashSet<Options, CustomPolicy>(policy).SetEquals(new[] { Options.A | Options.B, Options.B }), Is.True);
            Assert.That("A|B=1/B=2".AsSpan().ToDictionary<Options, int, CustomPolicy>(policy)[Options.A | Options.B], Is.EqualTo(1));
        }

        [Test]
        public void TryParse_ReportsTrailingColumnsSeparatelyFromCellFailures()
        {
            Assert.That(TextParser.TryParse<TryRow>("1,ok,extra", out _, out string trailing), Is.False);
            Assert.That(trailing, Does.Contain("cell: ok").And.Contain("unexpected trailing column"));
            Assert.That(TextParser.TryParse<TryRow>("bad,ok", out _, out string failed), Is.False);
            Assert.That(failed, Does.Contain("cell: bad").And.Not.Contain("trailing"));

            var policy = new CustomPolicy(colSep: '\t');
            Assert.That(TextParser.TryParse<PolicyTryRow<CustomPolicy>, CustomPolicy>("8\t0.5\tbeta\textra", policy, out _, out string policyReason), Is.False);
            Assert.That(policyReason, Does.Contain("unexpected trailing column"));

            var thrown = Assert.Throws<FormatException>(() => TextParser.Parse<Row>("1,ok,extra"));
            Assert.That(thrown.Message, Is.EqualTo(trailing));
        }

        private static int ReferenceColumnEnd(string text, int begin, QuoteEscapeMode mode)
        {
            bool inQuotes = false;
            for (int i = begin; i < text.Length; ++i)
            {
                char value = text[i];
                if (inQuotes && mode == QuoteEscapeMode.Backslash && value == '\\')
                {
                    ++i;
                    continue;
                }
                if (value == '"')
                {
                    if (inQuotes && mode == QuoteEscapeMode.Csv && i + 1 < text.Length && text[i + 1] == '"')
                        ++i;
                    else
                        inQuotes = !inQuotes;
                }
                else if (!inQuotes && value == ',')
                {
                    return i;
                }
            }
            return -1;
        }

        private static string ReferenceUnescape(string content, QuoteEscapeMode mode)
        {
            if (mode == QuoteEscapeMode.Csv)
                return content.Replace("\"\"", "\"");
            if (mode != QuoteEscapeMode.Backslash)
                return content;

            var builder = new System.Text.StringBuilder(content.Length);
            for (int i = 0; i < content.Length; ++i)
                builder.Append(content[i] == '\\' && i + 1 < content.Length ? content[++i] : content[i]);
            return builder.ToString();
        }

        private static bool IsReferenceSingleQuoted(string cell, QuoteEscapeMode mode)
        {
            if (cell.Length < 2 || cell[0] != '"')
                return false;
            for (int i = 1; i < cell.Length; ++i)
            {
                char value = cell[i];
                if (mode == QuoteEscapeMode.Backslash && value == '\\')
                {
                    ++i;
                    continue;
                }
                if (value != '"')
                    continue;
                if (mode == QuoteEscapeMode.Csv && i + 1 < cell.Length && cell[i + 1] == '"')
                {
                    ++i;
                    continue;
                }
                return i == cell.Length - 1;
            }
            return false;
        }

        [Test]
        public void Parsers_SupportExplicitSpanParsing()
        {
            var parser = new HexValueParser();
            Assert.That("15".AsSpan().TryToWith(out HexValue parsed, parser), Is.True);
            Assert.That(parsed.Value, Is.EqualTo(0x15));
            Assert.That("F".AsSpan().ToWith<HexValue, HexValueParser>(parser).Value, Is.EqualTo(0xF));
            Assert.That("xyz".AsSpan().TryToWith(out parsed, parser), Is.False);

            var reader = new LineReader("15,A;F");
            Assert.That(reader.TryReadNext(out var cell), Is.True);
            Assert.That(parser.TryParse(cell, out HexValue value), Is.True);
            Assert.That(value.Value, Is.EqualTo(0x15));
            Assert.That(reader.TryReadNext(out cell), Is.True);
            Assert.That(cell.TryToListWith(out List<HexValue> values, parser), Is.True);
            Assert.That(values.ConvertAll(static item => item.Value), Is.EqualTo(new[] { 10, 15 }));

            var policy = new CustomPolicy(colSep: '\t');
            var policyParser = new PolicyHexValueParser();
            Assert.That("20".AsSpan().TryToWith(out HexValue policyParsed, policy, policyParser), Is.True);
            Assert.That(policyParsed.Value, Is.EqualTo(0x20));
            Assert.That("F".AsSpan().ToWith<HexValue, CustomPolicy, PolicyHexValueParser>(policy, policyParser).Value, Is.EqualTo(0xF));

            var policyReader = new LineReader<CustomPolicy>("20\tA;F", policy);
            Assert.That(policyReader.TryReadNext(out cell), Is.True);
            Assert.That(policyParser.TryParse(cell, policy, out HexValue custom), Is.True);
            Assert.That(custom.Value, Is.EqualTo(0x20));
            Assert.That(policyReader.TryReadNext(out cell), Is.True);
            Assert.That(cell.TryToListWith(out List<HexValue> policyValues, policy, policyParser), Is.True);
            Assert.That(policyValues.ConvertAll(static item => item.Value), Is.EqualTo(new[] { 10, 15 }));
        }

        [Test]
        public void ParserWithWrappers_SupportThrowingCollections()
        {
            var parser = new HexValueParser();
            var intParser = new Parser<int>();

            var array = "A;F".AsSpan().ToArrayWith<HexValue, HexValueParser>(parser);
            CollectionAssert.AreEqual(new[] { 10, 15 }, Array.ConvertAll(array, static item => item.Value));

            var list = "A;F".AsSpan().ToListWith<HexValue, HexValueParser>(parser);
            CollectionAssert.AreEqual(new[] { 10, 15 }, list.ConvertAll(static item => item.Value));

            var set = "A|F".AsSpan().ToHashSetWith<HexValue, HexValueParser>(parser);
            CollectionAssert.AreEquivalent(new[] { 10, 15 }, new List<HexValue>(set).ConvertAll(static item => item.Value));

            var dictionary = "A=1|F=2".AsSpan().ToDictionaryWith<HexValue, int, HexValueParser, Parser<int>>(parser, intParser);
            Assert.That(dictionary[new HexValue { Value = 0xA }], Is.EqualTo(1));
            Assert.That(dictionary[new HexValue { Value = 0xF }], Is.EqualTo(2));

            var pair = "F=2".AsSpan().ToPairWith<HexValue, int, HexValueParser, Parser<int>>(parser, intParser);
            Assert.That((pair.Item1.Value, pair.Item2), Is.EqualTo((0xF, 2)));
            Assert.Throws<FormatException>(() => "xyz".AsSpan().ToArrayWith<HexValue, HexValueParser>(parser));

            var policy = CustomPolicy.Default;
            var policyParser = new PolicyHexValueParser();
            var policyIntParser = new Parser<int, CustomPolicy>();

            Assert.That("A;F".AsSpan().ToArrayWith<HexValue, CustomPolicy, PolicyHexValueParser>(policy, policyParser).Length, Is.EqualTo(2));
            Assert.That("A;F".AsSpan().ToListWith<HexValue, CustomPolicy, PolicyHexValueParser>(policy, policyParser).Count, Is.EqualTo(2));
            Assert.That("A|F".AsSpan().ToHashSetWith<HexValue, CustomPolicy, PolicyHexValueParser>(policy, policyParser).Count, Is.EqualTo(2));
            Assert.That("A=1|F=2".AsSpan().ToDictionaryWith<HexValue, int, CustomPolicy, PolicyHexValueParser, Parser<int, CustomPolicy>>(policy, policyParser, policyIntParser).Count, Is.EqualTo(2));
            Assert.That("F=2".AsSpan().ToPairWith<HexValue, int, CustomPolicy, PolicyHexValueParser, Parser<int, CustomPolicy>>(policy, policyParser, policyIntParser).Item1.Value, Is.EqualTo(0xF));
        }

        [Test]
        public void TableParser_HandlesHeadersWhitespaceExceptionsAndSelectableRollback()
        {
            string source = "id,name\r\n1,one\r\n\r\n2,\"two,quoted\"";
            List<Row> parsed = TextParser.Parse<Row>(source, skipFirstLine: true);
            Assert.That(parsed.Count, Is.EqualTo(2));
            Assert.That((parsed[1].Id, parsed[1].Name), Is.EqualTo((2, "two,quoted")));

            Assert.That(TextParser.TryParse<TryRow>(source, out List<TryRow> tried, out string reason, skipFirstLine: true), Is.True);
            Assert.That(reason, Is.Null);
            Assert.That(tried.Count, Is.EqualTo(2));
            Assert.That(TextParser.TryParse<TryRow>("", out _, out reason), Is.False);
            Assert.That(reason, Does.Contain("null or empty"));
            Assert.Throws<FormatException>(() => TextParser.Parse<Row>("id,name\nbad,value", skipFirstLine: true));

            var result = new List<TryRow> { new TryRow { Id = 99 } };
            Assert.That(TextParser.TryParse("1,ok\nbad,no", result, out reason, revertOnFailure: false), Is.False);
            Assert.That(result.Count, Is.EqualTo(1));
            Assert.That(result[0].Id, Is.EqualTo(1));

            result = new List<TryRow> { new TryRow { Id = 99 } };
            Assert.That(TextParser.TryParse("1,ok\nbad,no", result, out reason, revertOnFailure: true), Is.False);
            Assert.That(result.Count, Is.EqualTo(1));
            Assert.That(result[0].Id, Is.EqualTo(99));

            Assert.That(TextParser.TryParse("1,ok\n2,two", result, out reason, revertOnFailure: true), Is.True);
            Assert.That(result.ConvertAll(x => x.Id), Is.EqualTo(new[] { 1, 2 }));
            Assert.Throws<ArgumentNullException>(() => TextParser.TryParse<TryRow>("1,ok", null, out _));
        }

        [Test]
        public void TryParse_SupportsNestedTryParsableWithDefaultReader()
        {
            Assert.That(TextParser.TryParse<NestedTryRow>("7,0.25,alpha", out var rows, out string reason), Is.True, reason);
            Assert.That(rows[0].Data.Id, Is.EqualTo(7));
            Assert.That(rows[0].Data.Ratio, Is.EqualTo(0.25f));
            Assert.That(rows[0].Name, Is.EqualTo("alpha"));
        }

        [Test]
        public void ParseAndTryParse_SupportExplicitPolicyInterfaces()
        {
            var policy = new CustomPolicy(colSep: '\t');
            var parsed = TextParser.Parse<PolicyRow<CustomPolicy>, CustomPolicy>("7\t0.25\talpha", policy);
            Assert.That(parsed[0].Data.Id, Is.EqualTo(7));
            Assert.That(parsed[0].Data.Ratio, Is.EqualTo(0.25f));
            Assert.That(parsed[0].Name, Is.EqualTo("alpha"));

            Assert.That(TextParser.TryParse<PolicyTryRow<CustomPolicy>, CustomPolicy>("8\t0.5\tbeta", policy, out var tried, out string reason), Is.True, reason);
            Assert.That(tried[0].Data.Id, Is.EqualTo(8));
            Assert.That(tried[0].Data.Ratio, Is.EqualTo(0.5f));
            Assert.That(tried[0].Name, Is.EqualTo("beta"));
        }

        public sealed class Row : IParsable
        {
            public int Id;
            public string Name;
            public void Parse(ref LineReader reader)
            {
                Id = reader.Read<int>();
                Name = reader.Read<string>();
            }
        }

        public sealed class TryRow : ITryParsable
        {
            public int Id;
            public string Name;
            public bool TryParse(ref LineReader reader)
                => reader.TryRead(out Id) && reader.TryRead(out Name);
        }

        public struct NestedData : ITryParsable
        {
            public int Id;
            public float Ratio;

            public bool TryParse(ref LineReader reader)
                => reader.TryRead(out Id) && reader.TryRead(out Ratio);
        }

        public sealed class NestedTryRow : ITryParsable
        {
            public NestedData Data;
            public string Name;

            public bool TryParse(ref LineReader reader)
                => Data.TryParse(ref reader) && reader.TryRead(out Name);
        }

        public struct PolicyData
        {
            public int Id;
            public float Ratio;

            public void Parse<P>(ref LineReader<P> reader) where P : struct, IParsePolicy
            {
                Id = reader.Read<int>();
                Ratio = reader.Read<float>();
            }

            public bool TryParse<P>(ref LineReader<P> reader) where P : struct, IParsePolicy
                => reader.TryRead(out Id) && reader.TryRead(out Ratio);
        }

        public sealed class PolicyRow<P> : IParsable<P> where P : struct, IParsePolicy
        {
            public PolicyData Data;
            public string Name;

            public void Parse(ref LineReader<P> reader)
            {
                Data.Parse(ref reader);
                Name = reader.Read<string>();
            }
        }

        public sealed class PolicyTryRow<P> : ITryParsable<P> where P : struct, IParsePolicy
        {
            public PolicyData Data;
            public string Name;

            public bool TryParse(ref LineReader<P> reader)
                => Data.TryParse(ref reader) && reader.TryRead(out Name);
        }

        public struct HexValue { public int Value; }

        public readonly struct HexValueParser : IParser<HexValue>
        {
            public HexValue Parse(ReadOnlySpan<char> span)
                => TryParse(span, out var result) ? result : throw new FormatException();

            public bool TryParse(ReadOnlySpan<char> span, out HexValue result)
            {
                bool success = int.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value);
                result = new HexValue { Value = value };
                return success;
            }
        }

        public readonly struct PolicyHexValueParser : IParser<HexValue, CustomPolicy>
        {
            public HexValue Parse(ReadOnlySpan<char> span, CustomPolicy policy)
                => TryParse(span, policy, out var result) ? result : throw new FormatException();

            public bool TryParse(ReadOnlySpan<char> span, CustomPolicy policy, out HexValue result)
                => new HexValueParser().TryParse(span, out result);
        }
    }
}
