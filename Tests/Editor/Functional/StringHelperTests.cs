using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using CoreBuilder = FerryKit.Core.StringBuilderHelper;
using CoreString = FerryKit.Core.StringHelper;

namespace FerryKit.Core.Tests.Functional
{
    public class StringHelperTests
    {
        [TestCase(int.MinValue)]
        [TestCase(-1)]
        [TestCase(0)]
        [TestCase(9)]
        [TestCase(10)]
        [TestCase(99)]
        [TestCase(100)]
        [TestCase(int.MaxValue)]
        public void SizeFormatting_HandlesIntegerBoundaries(int size)
        {
            Assert.That(CoreString.Size("x", size), Is.EqualTo($"<size={size.ToString(CultureInfo.InvariantCulture)}>x</size>"));
        }

        [Test]
        public void SizeFormatting_UsesRichTextNumericSyntaxWithCustomNegativeSigns()
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NegativeSign = "minus";
            try
            {
                CultureInfo.CurrentCulture = culture;
                const string expected = "<size=-2147483648>x</size>";
                Assert.That(CoreString.Size("x", int.MinValue), Is.EqualTo(expected));
                Assert.That(CoreBuilder.AppendSize(new StringBuilder(), "x", int.MinValue).ToString(), Is.EqualTo(expected));
            }
            finally { CultureInfo.CurrentCulture = original; }
        }

        [Test]
        public void NumericStart_HandlesEveryCharacterWithoutOverflow()
        {
            for (int code = char.MinValue; code <= char.MaxValue; ++code)
            {
                char value = (char)code;
                bool expected = (value >= '0' && value <= '9') || value == '+' || value == '-';
                if (CoreString.IsNumericStart(value) != expected)
                    Assert.Fail($"Unexpected numeric-start result for character U+{code:X4}.");
            }
        }

        [Test]
        public void QuoteSearch_InvalidStartIndexesReturnNoMatch()
        {
            foreach (QuoteEscapeMode mode in Enum.GetValues(typeof(QuoteEscapeMode)))
            {
                foreach (int start in new[] { int.MinValue, -1, 3, int.MaxValue })
                    Assert.That("a,b".AsSpan().IndexOfUnquoted(',', start, mode), Is.EqualTo(-1));
            }
        }

        [Test]
        public void QuoteSearch_PreservesQuoteAndEscapeCharacterSearchBehavior()
        {
            Assert.That("\"".AsSpan().IndexOfUnquoted('"', QuoteEscapeMode.None), Is.EqualTo(-1));
            Assert.That("\"".AsSpan().IndexOfUnquoted('"', QuoteEscapeMode.Backslash), Is.EqualTo(-1));
            Assert.That("\\".AsSpan().IndexOfUnquoted('\\', QuoteEscapeMode.Backslash), Is.EqualTo(-1));
            Assert.That("\"".AsSpan().IndexOfUnquoted('"', QuoteEscapeMode.Csv), Is.Zero);
            Assert.That("\\".AsSpan().IndexOfUnquoted('\\', QuoteEscapeMode.None), Is.Zero);
        }

        [Test]
        public void QuoteSearch_MatchesScalarReferenceAcrossEscapesAndStartIndexes()
        {
            char[] alphabet = { 'a', ';', '"', '\\' };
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
                        for (int start = -1; start <= length; ++start)
                        {
                            int expected = ReferenceUnquotedSeparator(text, start, mode);
                            int actual = text.AsSpan().IndexOfUnquoted(';', start, mode);
                            if (actual != expected)
                                Assert.Fail($"Quote search mismatch: {text}, mode={mode}, start={start}, expected={expected}, actual={actual}.");
                        }
                    }
                }
            }
        }

        [Test]
        public void UnquotedSplitter_MatchesScalarReferenceTokenization()
        {
            char[] alphabet = { 'a', ';', '"', '\\' };
            var expected = new List<string>();
            var actual = new List<string>();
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
                        expected.Clear();
                        for (int begin = 0; begin < text.Length;)
                        {
                            int index = ReferenceUnquotedSeparator(text, begin, mode);
                            expected.Add(index == -1 ? text[begin..] : text[begin..index]);
                            begin = index == -1 ? text.Length : index + 1;
                        }
                        // Quote and backslash separators use the search-based fallback; ';' also matches the scalar reference.
                        foreach (char separator in new[] { ';', '"', '\\' })
                        {
                            actual.Clear();
                            var splitter = text.AsSpan().SplitUnquoted(separator, mode);
                            int count = splitter.Count();
                            foreach (var token in splitter)
                                actual.Add(token.ToString());
                            bool tokensMatch = separator != ';' || actual.SequenceEqual(expected);
                            int countElements = text.AsSpan().CountElements(separator, mode);
                            if (!tokensMatch || count != actual.Count || countElements != Math.Max(1, actual.Count))
                                Assert.Fail($"Split mismatch: {text}, mode={mode}, separator={separator}, expected=[{string.Join("|", expected)}], actual=[{string.Join("|", actual)}], count={count}, countElements={countElements}.");
                        }
                    }
                }
            }
        }

        [Test]
        public void UnquotedSplitter_CountMatchesEnumerationForLongCells()
        {
            // Long cells can take a different counting path from short cells on vector-accelerated runtimes.
            char[] alphabet = { 'a', 'b', ';', '"', '\\' };
            var random = new System.Random(7);
            for (int sample = 0; sample < 500; ++sample)
            {
                var buffer = new char[random.Next(1, 300)];
                for (int i = 0; i < buffer.Length; ++i)
                    buffer[i] = alphabet[random.Next(alphabet.Length)];
                string text = new(buffer);
                foreach (QuoteEscapeMode mode in Enum.GetValues(typeof(QuoteEscapeMode)))
                {
                    var splitter = text.AsSpan().SplitUnquoted(';', mode);
                    int enumerated = 0;
                    foreach (var _ in splitter)
                        ++enumerated;
                    if (splitter.Count() != enumerated)
                        Assert.Fail($"Count mismatch: {text}, mode={mode}, count={splitter.Count()}, enumerated={enumerated}.");
                }
            }
        }

        private static int ReferenceUnquotedSeparator(string text, int start, QuoteEscapeMode mode)
        {
            if (start < 0 || start >= text.Length)
                return -1;
            bool inQuotes = false;
            for (int i = 0; i < text.Length; ++i)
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
                else if (!inQuotes && value == ';' && i >= start)
                {
                    return i;
                }
            }
            return -1;
        }

        [Test]
        public void RichTextHelpers_CreateExpectedTags()
        {
            Assert.That(CoreString.Bold("x"), Is.EqualTo("<b>x</b>"));
            Assert.That(CoreString.Italic("x"), Is.EqualTo("<i>x</i>"));
            Assert.That(CoreString.Strike("x"), Is.EqualTo("<s>x</s>"));
            Assert.That(CoreString.Underline("x"), Is.EqualTo("<u>x</u>"));
            Assert.That(CoreString.Sub("x"), Is.EqualTo("<sub>x</sub>"));
            Assert.That(CoreString.Sup("x"), Is.EqualTo("<sup>x</sup>"));
            Assert.That(CoreString.Size("x", -12), Is.EqualTo("<size=-12>x</size>"));
            Assert.That(CoreString.Link("x", "url"), Is.EqualTo("<link=url>x</link>"));
            Assert.That(CoreString.Color("x", "red"), Is.EqualTo("<color=red>x</color>"));
            Assert.That(CoreString.Color("x", 0, 127, 255), Is.EqualTo("<color=#007FFF>x</color>"));
            Assert.That(FerryKit.StringHelper.Color("x", new Color32(1, 2, 255, 9)), Is.EqualTo("<color=#0102FF>x</color>"));
        }

        [Test]
        public void ColorHelpers_ClampIntegerChannelsAndAcceptMixedChannelTypes()
        {
            Assert.That(CoreString.Color("x", -1, 256, 16), Is.EqualTo("<color=#00FF10>x</color>"));
            Assert.That(CoreString.Color("x", int.MinValue, int.MaxValue, 255), Is.EqualTo("<color=#00FFFF>x</color>"));
            // Mixing byte channels with int literals must keep resolving to a single overload.
            byte channel = 1;
            Assert.That(CoreString.Color("x", channel, 2, 255), Is.EqualTo("<color=#0102FF>x</color>"));
            var sb = new StringBuilder();
            CoreBuilder.AppendColor(sb, "x", -1, 256, 16);
            CoreBuilder.AppendColor(sb, "y", channel, 2, 3);
            Assert.That(sb.ToString(), Is.EqualTo("<color=#00FF10>x</color><color=#010203>y</color>"));
        }

        [Test]
        public void RichTextAndTruncateHelpers_TolerateNullAndNonPositiveArguments()
        {
            Assert.That(CoreString.Bold(null), Is.EqualTo("<b></b>"));
            Assert.That(CoreString.Sub(null), Is.EqualTo("<sub></sub>"));
            Assert.That(CoreString.Size(null, 3), Is.EqualTo("<size=3></size>"));
            Assert.That(CoreString.Link(null, null), Is.EqualTo("<link=></link>"));
            Assert.That(CoreString.Color("x", (string)null), Is.EqualTo("<color=>x</color>"));
            Assert.That(CoreString.Color(null, 1, 2, 3), Is.EqualTo("<color=#010203></color>"));
            // The StringBuilder variants already treat null as empty through StringBuilder.Append.
            Assert.That(CoreBuilder.AppendLink(new StringBuilder(), null, null).ToString(), Is.EqualTo(CoreString.Link(null, null)));

            Assert.That(CoreString.Truncate("abcdef", 0), Is.Empty);
            Assert.That(CoreString.Truncate("abcdef", -1), Is.Empty);
            Assert.That(CoreString.Truncate("abcdef".AsSpan(), int.MinValue), Is.Empty);
            Assert.That(CoreString.Truncate("abcdef", 3, null), Is.EqualTo("abc"));
            Assert.That(CoreString.Truncate("abcdef".AsSpan(), 3, null), Is.EqualTo("abc"));
            Assert.That(CoreString.Truncate((string)null, -1), Is.Null);
        }

        [Test]
        public void SpanAndCaseHelpers_HandleBoundariesAndQuotedSeparators()
        {
            Assert.That(CoreString.TrimQuotes("\"a\"".AsSpan()).ToString(), Is.EqualTo("a"));
            Assert.That(CoreString.TrimEndOne("a;;".AsSpan(), ';').ToString(), Is.EqualTo("a;"));
            Assert.That(CoreString.TrimStartOne("..a".AsSpan(), '.').ToString(), Is.EqualTo(".a"));
            Assert.That("a,\"b,c\",d".AsSpan().IndexOfUnquoted(',', QuoteEscapeMode.Csv), Is.EqualTo(1));
            Assert.That("a,\"b,c\",d".AsSpan().IndexOfUnquoted(',', 2, QuoteEscapeMode.Csv), Is.EqualTo(7));
            Assert.That("\"a,b\",c".AsSpan().IndexOfUnquoted(',', 2, QuoteEscapeMode.Csv), Is.EqualTo(5));
            Assert.That("\"a,b\",c".AsSpan().IndexOfUnquoted(',', 2), Is.EqualTo(5));
            Assert.That("\"a\\\"b,c\",d".AsSpan().IndexOfUnquoted(',', QuoteEscapeMode.Backslash), Is.EqualTo(8));
            Assert.That("\"a\\\"b,c\",d".AsSpan().IndexOfUnquoted(',', 5, QuoteEscapeMode.Backslash), Is.EqualTo(8));
            Assert.That(CoreString.HasWhiteSpace((string)null), Is.False);
            Assert.That(CoreString.HasWhiteSpace("a b"), Is.True);
            Assert.That(CoreString.Truncate("abcdef", 5), Is.EqualTo("ab..."));
            Assert.That(CoreString.Truncate("abcdef".AsSpan(), 2), Is.EqualTo(".."));
            Assert.That(CoreString.ToCamelCase("URLValue"), Is.EqualTo("urlValue"));
            Assert.That(CoreString.ToPascalCase("value".AsSpan()), Is.EqualTo("Value"));
        }

        [Test]
        public void CaseAndTruncateHelpers_StringAndSpanOverloadsAgreeForLongInputs()
        {
            string tail = new('a', 600);
            string acronym = "URLValue" + tail;
            Assert.That(CoreString.ToCamelCase(acronym), Is.EqualTo("urlValue" + tail));
            Assert.That(CoreString.ToCamelCase(acronym.AsSpan()), Is.EqualTo("urlValue" + tail));
            Assert.That(CoreString.ToCamelCase("Url"), Is.EqualTo("url"));
            Assert.That(CoreString.ToPascalCase(tail), Is.EqualTo("A" + tail[1..]));
            Assert.That(CoreString.ToPascalCase(tail.AsSpan()), Is.EqualTo("A" + tail[1..]));
            Assert.That(CoreString.Truncate(tail, 550), Is.EqualTo(tail[..547] + "..."));
            Assert.That(CoreString.Truncate(tail.AsSpan(), 550, "~"), Is.EqualTo(tail[..549] + "~"));
            Assert.That(CoreString.Truncate(tail, 600), Is.SameAs(tail));
        }

        [Test]
        public void StringBuilderHelpers_AppendEveryTagShape()
        {
            var sb = new StringBuilder();
            CoreBuilder.AppendBold(sb, "b");
            CoreBuilder.AppendItalic(sb, "i");
            CoreBuilder.AppendStrike(sb, "s");
            CoreBuilder.AppendUnderline(sb, "u");
            CoreBuilder.AppendSub(sb, "sub");
            CoreBuilder.AppendSup(sb, "sup");
            CoreBuilder.AppendSize(sb, "z", 4);
            CoreBuilder.AppendLink(sb, "l", "u");
            CoreBuilder.AppendColor(sb, "c", "red");
            FerryKit.StringBuilderHelper.AppendColor(sb, "h", new Color32(10, 11, 12, 0));
            Assert.That(sb.ToString(), Is.EqualTo("<b>b</b><i>i</i><s>s</s><u>u</u><sub>sub</sub><sup>sup</sup><size=4>z</size><link=u>l</link><color=red>c</color><color=#0A0B0C>h</color>"));
        }
    }
}
