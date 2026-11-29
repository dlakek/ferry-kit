using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using FerryKit.Core;
using NUnit.Framework;

namespace FerryKit.Tests
{
    /// <summary>
    /// Stopwatch probes for the parser hot paths. They run in Editor Play Mode (Mono) and in IL2CPP Players,
    /// and report each probe as <c>PERF|name|ns/op</c> so runs can be compared line by line.
    /// </summary>
    [TestFixture, Category("Performance")]
    public class ParserPlayerPerformanceTests
    {
        private const int _sampleCount = 7;

        [Flags] private enum Options : byte { None = 0, A = 1, B = 2, C = 4 }

        private static int _sink;

        [Test, Explicit("Run explicitly when collecting parser performance measurements.")]
        public void NumericCells()
        {
            ReadOnlyMemory<char> intText = "123456".AsMemory();
            ReadOnlyMemory<char> negativeText = "-98765".AsMemory();
            ReadOnlyMemory<char> longText = "1234567890123".AsMemory();
            ReadOnlyMemory<char> uintText = "4000000000".AsMemory();
            ReadOnlyMemory<char> byteText = "200".AsMemory();
            ReadOnlyMemory<char> paddedText = " 42".AsMemory();
            ReadOnlyMemory<char> floatText = "3.14159".AsMemory();
            ReadOnlyMemory<char> negativeFloatText = "-0.25".AsMemory();
            ReadOnlyMemory<char> doubleText = "12345.678".AsMemory();
            ReadOnlyMemory<char> exponentText = "1.5e3".AsMemory();

            Run("int 123456", () => intText.Span.TryToInt(out int value) ? value : 0);
            Run("int -98765", () => negativeText.Span.TryToInt(out int value) ? value : 0);
            Run("long 13 digits", () => longText.Span.TryToLong(out long value) ? (int)value : 0);
            Run("uint 4000000000", () => uintText.Span.TryToUInt(out uint value) ? (int)value : 0);
            Run("byte 200", () => byteText.Span.TryToByte(out byte value) ? value : 0);
            Run("int padded fallback", () => paddedText.Span.TryToInt(out int value) ? value : 0);
            Run("int To T", () => intText.Span.To<int>());
            Run("float 3.14159", () => floatText.Span.TryToFloat(out float value) ? (int)value : 0);
            Run("float -0.25", () => negativeFloatText.Span.TryToFloat(out float value) ? (int)(value * 4) : 0);
            Run("double 12345.678", () => doubleText.Span.TryToDouble(out double value) ? (int)value : 0);
            Run("float exponent fallback", () => exponentText.Span.TryToFloat(out float value) ? (int)value : 0);
        }

        [Test, Explicit("Run explicitly when collecting parser performance measurements.")]
        public void EnumCells()
        {
            ReadOnlyMemory<char> name = "B".AsMemory();
            ReadOnlyMemory<char> flags = "A|B|C".AsMemory();
            ReadOnlyMemory<char> numeric = "2".AsMemory();

            Run("enum name", () => name.Span.TryTo(out Options value) ? (int)value : 0);
            Run("enum flags A-B-C", () => flags.Span.TryTo(out Options value) ? (int)value : 0);
            Run("enum numeric", () => numeric.Span.TryTo(out Options value) ? (int)value : 0);
        }

        [Test, Explicit("Run explicitly when collecting parser performance measurements.")]
        public void CollectionCells()
        {
            ReadOnlyMemory<char> ints = "1;2;3;4;5;6;7;8".AsMemory();
            ReadOnlyMemory<char> floats = "1.5;2.25;3.125;4;5.5;6.75;7;8.5".AsMemory();
            ReadOnlyMemory<char> set = "1|2|3|4|5|6|7|8".AsMemory();
            ReadOnlyMemory<char> pairs = "1=10|2=20|3=30|4=40".AsMemory();
            ReadOnlyMemory<char> strings = "alpha;bravo;charlie;delta".AsMemory();
            ReadOnlyMemory<char> fixedInts = "1;2;3;4".AsMemory();

            Run("int[8] ToArray", () => ints.Span.ToArray<int>().Length, 200_000);
            Run("float List[8]", () => floats.Span.ToList<float>().Count, 200_000);
            Run("int HashSet[8]", () => set.Span.ToHashSet<int>().Count, 200_000);
            Run("int Dictionary[4]", () => pairs.Span.ToDictionary<int, int>().Count, 200_000);
            Run("string[4] ToArray", () => strings.Span.ToArray<string>().Length, 200_000);
            Run("FixedArray4 int", () =>
            {
                var values = new FixedArray4<int>();
                return values.TryParse(fixedInts.Span) ? values.Count : 0;
            });
        }

        [Test, Explicit("Run explicitly when collecting parser performance measurements.")]
        public void RowsAndSearch()
        {
            ReadOnlyMemory<char> row = "12,345,6.5,-7,0.25,B,name,1;2;3".AsMemory();
            ReadOnlyMemory<char> quoted = "alpha,\"bravo,charlie\",delta".AsMemory();
            ReadOnlyMemory<char> wide = string.Join(",", new string[32]).AsMemory();
            ReadOnlyMemory<char> csvString = "\"say \"\"hi\"\" now\"".AsMemory();

            Run("LineReader numeric row", () =>
            {
                var reader = new LineReader(row.Span);
                reader.TryRead(out int a);
                reader.TryRead(out int b);
                reader.TryRead(out float c);
                reader.TryRead(out int d);
                reader.TryRead(out float e);
                reader.TryRead(out Options f);
                reader.TryRead(out string g);
                reader.TryRead(out int[] h);
                return a + b + (int)c + d + (int)e + (int)f + g.Length + h.Length;
            }, 200_000);
            Run("IndexOfUnquoted quoted CSV", () => quoted.Span.IndexOfUnquoted(',', QuoteEscapeMode.Csv));
            Run("LineReader 32 empty cells", () =>
            {
                var reader = new LineReader(wide.Span);
                int count = 0;
                while (reader.TryReadNext(out _))
                    ++count;
                return count;
            });
            Run("LineReader quoted CSV string", () => new LineReader(csvString.Span).Read<string>().Length);
        }

        [Test, Explicit("Run explicitly when collecting parser performance measurements.")]
        public void LongCells()
        {
            ReadOnlyMemory<char> paddedInt = (new string('0', 4096) + "42").AsMemory();
            ReadOnlyMemory<char> unquotedLine = (new string('x', 4096) + "\n3").AsMemory();
            ReadOnlyMemory<char> backslashLine = ("\"" + new string('x', 4096) + "\"\n3").AsMemory();
            ReadOnlyMemory<char> quotedList = "\"a;b\";\"c;d\";\"e;f\";\"g;h\"".AsMemory();

            Run("int 4096 leading zeros", () => paddedInt.Span.TryToInt(out int value) ? value : -1, 20_000);
            foreach (int length in new[] { 8, 16, 24, 32, 48, 64, 128, 4096 })
            {
                ReadOnlyMemory<char> quotedLine = ("1,\"" + new string('x', length) + "\",2\n3").AsMemory();
                Run($"line with {length}-char quoted field", () => quotedLine.Span.IndexOfUnquoted('\n', QuoteEscapeMode.Csv), length > 128 ? 20_000 : 1_000_000);
            }
            Run("line with 4096 unquoted chars", () => unquotedLine.Span.IndexOfUnquoted('\n', QuoteEscapeMode.Csv), 20_000);
            Run("backslash line with 4096-char quoted field", () => backslashLine.Span.IndexOfUnquoted('\n', QuoteEscapeMode.Backslash), 20_000);
            Run("split 4 quoted elements", () =>
            {
                int sum = 0;
                foreach (var token in quotedList.Span.SplitUnquoted(';', QuoteEscapeMode.Csv))
                    sum += token.Length;
                return sum;
            });
        }

        [Test, Explicit("Run explicitly when collecting parser performance measurements.")]
        public void Tables()
        {
            string numericTable = CreateNumericTable(4096);
            string quotedTable = CreateQuotedTable(4096);

            Run("4096-row numeric table", () => TextParser.TryParse(numericTable, out List<NumericRow> rows, out _, skipFirstLine: true) ? rows.Count : -1, 60);
            Run("4096-row quoted table", () => TextParser.TryParse(quotedTable, out List<QuotedRow> rows, out _, skipFirstLine: true) ? rows.Count : -1, 60);
        }

        [Test, Explicit("Run explicitly when collecting parser performance measurements.")]
        public void StringTransforms()
        {
            ReadOnlyMemory<char> pascal = "HTTPServerResponseName".AsMemory();
            ReadOnlyMemory<char> camel = "serverResponseName".AsMemory();
            ReadOnlyMemory<char> sentence = "The quick brown fox jumps over the lazy dog".AsMemory();
            ReadOnlyMemory<char> longPascal = ("URL" + new string('a', 700)).AsMemory();
            ReadOnlyMemory<char> escaped = "\"a \"\"quoted\"\" value with some length\"".AsMemory();

            Run("ToCamelCase span", () => pascal.Span.ToCamelCase().Length);
            Run("ToPascalCase span", () => camel.Span.ToPascalCase().Length);
            Run("Truncate span", () => sentence.Span.Truncate(20).Length);
            Run("ToCamelCase span 703", () => longPascal.Span.ToCamelCase().Length, 50_000);
            Run("ToStr CSV escaped", () => escaped.Span.ToStr().Length);
        }

        private static void Run(string name, Func<int> operation, int iterations = 1_000_000)
        {
            int warmup = Math.Max(iterations / 10, 10);
            for (int i = 0; i < warmup; ++i)
                _sink += operation();

            var samples = new double[_sampleCount];
            for (int sample = 0; sample < _sampleCount; ++sample)
            {
                int sum = 0;
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < iterations; ++i)
                    sum += operation();
                long elapsed = Stopwatch.GetTimestamp() - start;
                _sink += sum;
                samples[sample] = elapsed * (1_000_000_000d / Stopwatch.Frequency) / iterations;
            }
            Array.Sort(samples);
            string line = $"PERF|{name}|{samples[_sampleCount / 2]:F2}";
            TestContext.Out.WriteLine(line);
            UnityEngine.Debug.Log(line);
        }

        private static string CreateNumericTable(int rowCount)
        {
            var builder = new StringBuilder("id,count,scale,offset,options,name");
            for (int i = 0; i < rowCount; ++i)
            {
                builder.Append('\n').Append(i).Append(',').Append(i * 37 % 1000).Append(',')
                    .Append(((i % 100) / 8.0).ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append((-(i % 50) / 4.0).ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(i % 3 == 0 ? "A" : i % 3 == 1 ? "B|C" : "C").Append(",name").Append(i);
            }
            return builder.ToString();
        }

        private static string CreateQuotedTable(int rowCount)
        {
            var builder = new StringBuilder("id,text,values");
            for (int i = 0; i < rowCount; ++i)
                builder.Append('\n').Append(i).Append(",\"text, with comma ").Append(i).Append("\",\"1;2;3\"");
            return builder.ToString();
        }

        private sealed class NumericRow : ITryParsable
        {
            public int Id;
            public int Count;
            public float Scale;
            public double Offset;
            public Options Flags;
            public string Name;

            public bool TryParse(ref LineReader reader)
                => reader.TryRead(out Id) && reader.TryRead(out Count) && reader.TryRead(out Scale)
                    && reader.TryRead(out Offset) && reader.TryRead(out Flags) && reader.TryRead(out Name);
        }

        private sealed class QuotedRow : ITryParsable
        {
            public int Id;
            public string Text;
            public int[] Values;

            public bool TryParse(ref LineReader reader)
                => reader.TryRead(out Id) && reader.TryRead(out Text) && reader.TryRead(out Values);
        }
    }
}
