# 🛳️ Ferry Kit
**Ferry Kit** is a collection of Unity utility scripts and common patterns designed to streamline your development journey.

> "Designed to ferry your project to completion with efficiency."

Unlike heavy frameworks, Ferry Kit aims for **performance and memory optimization** in frequently used patterns (like Singletons, ID Pooling, and Logging), while providing various **convenience features** to improve developer productivity.

## 🌟 Key Philosophy
* **Optimization-Oriented**: Focuses on minimizing GC allocations (boxing avoidance) and runtime overhead (aggressive inlining).
* **Essential Patterns**: Implements "Must-Have" patterns for game development in a clean, reusable structure.
* **Developer Convenience**: Provides handy tools to simplify repetitive tasks.

## Parsing rows and values

The default wrapper selects the built-in Parser, so common calls do not expose Parser type arguments:

```csharp
var reader = new LineReader("7,1;2;3,active".AsSpan());
reader.TryRead(out int id);
reader.TryRead(out List<int> values);
reader.TryRead(out string state);

if (reader.HasRemaining)
    reader.SkipRemaining(); // opt in when trailing columns are intentionally ignored
```

`TryReadNext` distinguishes an actual empty cell (`true` with an empty span) from a missing cell (`false`). Empty strings and collections are valid; empty scalar, enum, date, and boolean cells fail. Row parsers reject unconsumed trailing columns unless they explicitly call `SkipRemaining()`.

Custom policies keep the same convenient shape:

```csharp
var policy = new CustomPolicy(colSep: '|', arrSep: '/');
var reader = new LineReader<CustomPolicy>("7|1/2/3".AsSpan(), policy);
reader.TryRead(out int id);
reader.TryRead(out List<int> values);
```

Use `CustomPolicy.Default` when the generic policy type must be `CustomPolicy` without any overrides. Unity's C# 9 compiler zero-initializes `new CustomPolicy()` instead of invoking its optional-parameter constructor.

A cell or string value loses its outer quotes only when it is exactly one quoted section, so collection elements can be quoted individually: `1,"a;b";"c;d"` reads its second cell as the list `a;b`, `c;d`, and `"k1"="v1"|"k2"="v2"` reads as a dictionary. String values unescape only quoted text, using the policy's `QuoteEscapeMode`: `Csv` turns `""` into `"`, `Backslash` drops each escaping backslash, and `None` keeps the content. Other text, such as `"a"x"b"`, keeps its quotes. In `Csv` mode a doubled quote outside quotes still reads as one quote, because a quoted cell is handed out without unescaping: `1,"say ""hi"";bye"` reads its second cell as the list `say "hi"`, `bye`. An element made only of doubled quotes, such as `""`, is itself a quoted section and reads as empty. In `Backslash` mode every quote inside a quoted cell is escaped, so collection and pair reads honor escapes anywhere in such a cell: `"x\"y;z"` reads as the list `x"y`, `z`, and `\;` keeps a separator inside an element. `TryReadNext` still returns the quoted content as written, so custom parsers see the escapes.

Escaped separators also work in typed elements. With `arrSep: '.'` and `QuoteEscapeMode.Backslash`, `ReadList<float>()` reads `"1\.5.2"` as `[1.5f, 2f]`.

Enum flags are always joined with `|`, which is also the default set and dictionary separator. To keep combined flags in one set or dictionary element, choose another separator:

```csharp
var policy = new CustomPolicy(setSep: '/', dictSep: '/');
var flags = "A|B/C".AsSpan().ToHashSet<MyFlags, CustomPolicy>(policy); // { A | B, C }
```

Nested collections and custom values use a struct Parser. Implement `IParser<T>` for the default path or `IParser<T, P>` for a policy path, read the cell explicitly, and pass it to the Parser or a span collection helper. Parsers are passed by value, so keep them stateless:

```csharp
if (reader.TryReadNext(out var cell))
    cell.TryToWith(out CustomValue value, parser);

if (reader.TryReadNext(out cell))
    cell.TryToListWith(out List<CustomValue> values, parser);

List<CustomValue> requiredValues = cell.ToListWith<CustomValue, CustomValueParser>(parser);
```

Custom parsers can tokenize a cell with `SplitUnquoted`, which applies the same quote handling as the span collection helpers such as `ToList`. In `Backslash` mode, `LineReader<P>`'s own collection reads also honor escapes anywhere in a quoted cell, which a custom parser working from `TryReadNext` does not get. A trailing separator does not produce an empty final token, and `Count()` does not advance the splitter:

```csharp
var tokens = cell.SplitUnquoted(policy.ArrSep, policy.EscapeMode);
var values = new CustomValue[tokens.Count()];
int index = 0;
foreach (var token in tokens)
    values[index++] = parser.Parse(token, policy);
```

## Fixed arrays

Built-in unmanaged values retain the simple API:

```csharp
var values = new FixedArray4<uint>();
values.TryParse("1;2;3".AsSpan());

var reader = new LineReader("4;5;6".AsSpan());
reader.TryRead(ref values);
```

Fixed arrays use the built-in parser for supported unmanaged scalar and enum element types. To customize separators, call `TryParse(span, policy)` or use `LineReader<P>.TryRead(ref values)`. There is currently no public `IParser` overload for custom FixedArray element types. Parsing commits only after every element succeeds, so a failed parse preserves the previous count and elements.

In `Backslash` mode a fixed array parses a quoted cell as written, without the escape handling of `LineReader<P>`'s collection reads, so its elements cannot contain escaped separators.

Unity serializes the elements only for types it supports. `DateTime` and enums wider than 32 bits parse, but a serialized fixed array of them, such as a `DataTable` row field, keeps its count and loses its values. Store ticks as `long`, or use a 32-bit enum, for values that must survive serialization.

## DataTable migration

`DataTable<T>` no longer exposes its mutable backing `DataList`. Read through `Count`, the indexer, or its concrete enumerator:

```csharp
for (int i = 0; i < table.Count; ++i)
    Consume(table[i]);

foreach (var row in table)
    Consume(row);
```

`Load` parses into a replacement list and swaps it only on success, preserving serialized data after a failed reimport.

## ID pools

`CircularIdPool<T, TOp>` and `RecyclableIdPool<T, TOp>` include both `startId` and `maxId`, including single-ID ranges. Zero-based unsigned ranges are supported. Circular pools wrap without tracking live IDs; recyclable pools reject exhaustion until an ID is released.

`BitArrayIdPool<T, TOp>` tracks a fixed contiguous range, rejects invalid or duplicate releases, and detects exhaustion in constant time. Finding a free ID checks 64 IDs per step and skips fully used words, so a search takes roughly `capacity / 64` word checks instead of `capacity` bit checks.

## Validation

This repository does not include a Unity test host or automated test runner. Run validation locally from the Unity project that consumes this package.

Tests marked `Explicit` are benchmark probes; run them explicitly when collecting performance measurements. Performance tests live in their own assembly, which compiles only when the Performance Testing package (`com.unity.test-framework.performance` 2.0 or newer) is installed, so the functional tests do not depend on it.

Exercise core boundary tests with overflow checking both enabled and disabled. Standalone .NET tests and reference-assembly compilation do not validate Unity object lifetimes, AssetDatabase operations, or Mono/IL2CPP Player behavior.
