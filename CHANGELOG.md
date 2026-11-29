# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.3.2] - 2026-11-29

### Added

- Added player tests that compare integer, float, and enum number parsing with the BCL and quote-aware searching with the previous search implementations on the runtime under test, and Stopwatch probes for the parser hot paths that run in Play Mode and in IL2CPP Players.

### Changed

- Integer conversions parse plain decimal text, an optional sign and up to 19 digits within the type's range, without the BCL, and pass everything else to it, such as whitespace, out-of-range values, or a negative sign for an unsigned type, so results and exceptions are unchanged. This covers the integer `ToX` and `TryToX` helpers, `To<T>` and `TryTo<T>`, collection and fixed-array elements, and numeric enum text. Integer cells parse about 40% faster on Mono and 35% faster on IL2CPP; text that falls back to the BCL, such as `" 42"`, costs a few nanoseconds more.
- Float conversions parse plain decimals with at most 8 fractional digits and a significand of at most 2^24 with one correctly rounded division of exact operands, which gives the same float as the BCL. Float cells parse about 50% faster on Mono and IL2CPP; text that falls back to the BCL, such as `1.5e3`, costs a few nanoseconds more. Doubles keep the BCL because Mono's double parsing is not always correctly rounded, so a correctly rounded fast path would change the last bit of a few values, such as `0.31003`.
- On runtimes without hardware-accelerated `Vector` operations, such as Mono and IL2CPP, `IndexOfUnquoted` finds a separator other than a quote or backslash with a scalar loop instead of calling `IndexOfAny` for each token, like the element count already did. Column, element, pair, line, fixed-array, and enum-flag splitting use it; the closing quote of a column that starts with a quote is still searched, and vector-accelerated runtimes such as CoreCLR keep the vectorized search. In `Csv` and `None` modes, this scan and the element count read the first 32 characters of a quoted section and find the rest of a longer one with `IndexOf`, which is about twice as fast over long sections on Mono, so long quoted fields search as fast as before. `Backslash` sections stay in the scalar loop, which is faster than `IndexOfAny` at any length. Searching a CSV line whose quoted field is up to 32 characters long is 20 to 55% faster on Mono and IL2CPP, and a row of 32 empty cells reads about 23% faster on Mono. Long unquoted text and backslash-mode quoted sections search 2 to 5 times faster on IL2CPP, whose `IndexOfAny` is slow.
- `TryTo<T>` caches whether `T` is an enum instead of calling `Type.IsEnum`, enum parsing no longer scans the text for whitespace before splitting flags, and ordinal enum name lookups compare characters directly. Enum cells parse 30 to 55% faster on Mono and IL2CPP.
- Enum value lookups sort the value bits themselves instead of relying on the order of `Enum.GetValues`.
- Reorganized internals without changing behavior: backslash-mode collection rewriting moved from `ParseHelper.Quote.cs` to `ParseHelper.Backslash.cs`, and `BitArrayIdPool.ReleaseId` checks the ID against a precomputed last ID.

## [0.3.1] - 2026-11-29

### Added

- Added `ParseHelper.ToStr(QuoteEscapeMode)` for unescaping quoted text with an explicit escape mode.
- Added `ParseHelper.ToEnum<T, P>` and `TryToEnum<T, P>`, which apply a policy's `IgnoreCase` to enum parsing.

### Changed

- A string value loses its quotes only when it is exactly one quoted section, the rule `LineReader` cells now follow, so a value of several sections such as `"a"x"b"` keeps its quotes. In `Csv` mode a doubled quote outside quotes still reads as one quote, so the elements of a quoted cell such as `"say ""hi"";bye"` decode as before.
- String reads follow the policy's `QuoteEscapeMode`: `Backslash` removes escaping backslashes inside quoted sections, and `None` keeps quoted content unchanged.
- Integer color channels are clamped to 0–255 instead of keeping only their low byte.
- Singletons share one application-quit flag. `Application.quitting` is subscribed once per domain, so callbacks subscribed later never run ahead of it, and the Editor restores the subscription after a script reload during Play Mode, including when the scene has no singleton instances. In the Editor the flag is also set when Play Mode starts exiting, so an earlier quitting callback that reads a singleton or throws cannot bypass it. Each instance also handles `OnApplicationQuit`. The scene search on a cache miss moved out of the inlined `Instance` getter.
- Singleton fallbacks create a missing instance or log its absence only in Play Mode, so Edit Mode code no longer adds GameObjects to the edited scene.
- Documented that singletons must be placed on root objects to persist across scene loads, because Unity applies `DontDestroyOnLoad` only to roots.
- `Truncate` returns an empty string for a non-positive length and treats a null suffix as empty. Rich-text helpers format null text and attribute values as empty strings, like their `StringBuilder` counterparts.
- `ListHelper.Assign` and `Append` with a creator throw `ArgumentNullException` for a null creator before changing the list, even when the count is zero or negative, where they used to do nothing.
- `TextParser.TryParse` failure reasons identify unconsumed trailing columns, matching the `Parse` exception message.
- `ArrayHelper.FindAll` stages sparse matches in pooled chunks. Each full chunk is copied directly into the final result. After 64K staged matches, a large remaining tail uses a private array that can be returned directly if every remaining item matches. The first call also pays for any pool buffers it creates.
- The `Dictionary`, `HashSet`, and `LinkedList` `ForEach` helpers drive their enumerators without `foreach`, whose try/finally kept Mono from inlining them.
- `DevLog` compiles its calls for `UNITY_INCLUDE_INSTRUMENTATION` on Unity 6.6 and newer, and keeps honoring `DEVELOPMENT_BUILD` until Unity stops defining it in 6.8 and the 7000 series, without the UAC0009 deprecation warning.
- Performance tests moved to their own assembly, which compiles only when the Performance Testing package is installed; the functional tests no longer reference it.
- Documented that Unity does not serialize `DateTime` or enums wider than 32 bits, so a serialized fixed array of them keeps its count and loses its values.
- Documented that enum flags always use `|`, and that sets and dictionaries of combined flags need a policy with another set or dictionary separator.

### Fixed

- `LineReader` no longer strips the outer quotes of a cell made of several quoted sections, such as `"a;b";"c;d"` or `"k1"="v1"|"k2"="v2"`, which broke collection and dictionary cells. Detecting a single quoted section is part of the column scan, which also drops one search per quoted cell: reading quoted cells is about 13% faster on Mono, and unquoted cells keep their previous search path.
- `LineReader<P>` string reads unescape quoted cells with the policy's escape mode instead of always applying CSV rules.
- In `Backslash` mode, `LineReader<P>` resolves collection and pair boundaries before decoding escapes and converting the elements. With a period as the array separator, `"1\.5.2"` reads as the two floats `1.5` and `2`. Fixed arrays still parse the quoted cell as written.
- `ArrayHelper.GetRange` throws `ArgumentNullException` for a null array and `ArgumentOutOfRangeException` for an invalid range even when `index + count` overflows, no longer looks up the element type through reflection for ordinary arrays, and on Mono no longer throws for covariant arrays, whose copy keeps their element type.
- `SingletonDynamic<T>.Instance` no longer creates a GameObject when it is first accessed during application quit.
- The first singleton instance to run `Awake` replaces an inactive instance that a lookup cached before its `Awake`, instead of destroying itself as a duplicate. An active instance handed out by a lookup keeps its place among duplicates.
- Inactive singleton instances found by lookup before their `Awake` are reset when entering Play Mode with domain reload disabled.
- The data importer disposes its `SerializedObject` explicitly.

## [0.3.0] - 2026-11-04

### Added

- Added `ParseHelper.SplitUnquoted` and the `UnquotedSplitter` token enumerator so custom parsers can reuse the built-in quote-aware tokenization. `UnquotedSplitter.Count()` counts the remaining tokens without advancing the splitter.

### Changed

- Bit-array ID pools store usage in 64-bit words, detect exhaustion in constant time, and skip fully used words while searching for a free ID. A worst-case allocation in a 64K-ID pool is roughly 140 to 270 times faster on Mono.
- Collection parsing counts elements in one scalar pass that tracks the quote state instead of searching once per token. Short-element arrays, lists, and sets parse about 20% faster on Mono, and vector-accelerated runtimes keep the search for cells longer than 64 characters.
- Array, list, set, and dictionary parsing share `UnquotedSplitter` instead of separate scanning loops; short-token enum-flag and fixed-array paths keep manual loops for Mono throughput.
- Fixed-array parsing commits and clears its items through a span over the fixed storage.
- `DataTable<T>` lets `TextParser` estimate its row capacity instead of always reserving 100 rows.
- Array searches delegate to `System.Array` for consistent null, predicate, and range validation.
- `FindAll` allocates temporary storage only after its first match, sized to the remaining input, while preserving predicate mutations to the source array.
- Reorganized internals for readability without changing public APIs: quote-aware scanning lives in `ParseHelper.Quote.cs`, `UnquotedSplitter` has its own file, ID pools share constructor validation, and the data importer window uses descriptive member names.

### Removed

- Removed the unused internal `PreserveAttribute`.

### Fixed

- Failed enum flag parsing returns the default value instead of a partially accumulated value.
- Boolean parsing, numeric-start detection, negative fixed-array and fallback indexes, size formatting, quote-search indexes, and numeric conversions preserve their contracts with checked arithmetic.
- Circular and recyclable ID pools support inclusive single-ID ranges and zero-based unsigned allocation without underflow.
- Bit-array ID releases validate the ID range before subtraction and narrowing conversions.
- Quote searches preserve the established behavior for quote and backslash search characters.
- Rich-text size values use invariant numeric syntax even with custom culture negative signs.
- Data importer settings prefer the default asset, require explicit selection for multiple alternatives, and create files relative to the project's Assets directory without overwriting an existing file or saving unrelated assets.
- Singleton lookups reject cached Unity objects destroyed while inactive, even if `OnDestroy` never cleared the cache.

## [0.2.0] - 2026-07-19

### Added

- Added strict `LineReader` cell-state APIs (`TryReadNext`, `HasRemaining`, and `SkipRemaining`) and trailing-column validation.
- Added default and policy scalar/collection parsing paths without runtime generic-method construction.
- Added scalar and collection `ToWith` / `TryToWith` entry points for default-policy and policy-aware custom parsers.
- Added explicit Parser paths for nested and custom scalar/collection values.
- Added default-policy and explicit-policy parsing and reader support for `FixedArray2` through `FixedArray5` with supported unmanaged element types.
- Added safe public numeric-start, boundary-whitespace, and quote-boundary string helpers while keeping unchecked variants internal.
- Added a Unity 6 host project, EditMode and runtime player test assemblies, Performance Testing coverage, and self-hosted Windows/Android IL2CPP validation scripts.

### Changed

- Replaced the `ParseHelper.Parser<T, P>` / `TryParser<T, P>` delegates with struct-constrained `IParser<T>` / `IParser<T, P>` contracts and the built-in `Parser` / `ParserAdapter` implementations.
- Moved `ParseHelper.Default` / `ParseHelper.Custom` to `DefaultPolicy` / `CustomPolicy`, and moved their shared constants to `ParsePolicyDefaults`.
- Replaced `IParsableWithPolicy` / `ITryParsableWithPolicy` with the policy-specific `IParsable<P>` / `ITryParsable<P>` interfaces.
- Moved `StringHelper.QuoteEscapeMode` to `QuoteEscapeMode`; use `ParseHelper.IndexOfUnquoted` with `QuoteEscapeMode.Csv` instead of `StringHelper.IndexOfUnquoted` or `StringHelper.IndexOfUnquotedCsv`.
- Removed parser-taking `LineReader` overloads; custom values now read a cell explicitly before invoking their parser.
- Arrays, lists, sets, and dictionaries now count elements first and allocate exact initial capacity.
- Renamed public named arguments from `isSkipFirstLine` to `skipFirstLine` and `isRevertWhenFail` to `revertOnFailure`; parser arguments now consistently use `span`, `result`, and `policy`.
- `DataTable<T>` imports atomically and exposes `Count`, an indexer, and a concrete list enumerator instead of its mutable backing list.
- `ListHelper.Append` uses geometric growth for positive counts and preserves the previous no-op behavior for negative counts.
- Enum caches initialize only the lookup features each enum uses.
- Default text parsing uses a bounded multi-row capacity estimate while keeping single-row allocation small.

### Fixed

- Added `CustomPolicy.Default` as the explicit fully initialized default instance because C# 9 zero-initializes `new CustomPolicy()`.
- `LineReader` empty cells are now distinct from missing cells: strings and collections accept empty cells while scalar values reject them.
- Start-index quote searches now preserve quote state before the requested index while internal parser loops retain boundary-based scanning.
- Default text parsing excludes quoted embedded newlines from its bounded row-capacity estimate.
- Fixed arrays parse into stack storage and commit only after complete success, preserving their previous value on failure.
- Fixed-array indexers remain readonly to avoid defensive copies in readonly contexts.
- Data importer settings and data-table storage initialize their serialized lists, and successful imports save only the modified destination asset.
- Unity validation scripts resolve their default project and output paths after parameter binding, remove stale result XML, and validate the NUnit result status and counters.
- Self-hosted pull-request validation skips fork branches and runs with read-only repository contents permission.
- Removed runtime `GetMethod`, `MakeGenericMethod`, and delegate construction from default parsing paths.

## [0.1.1] - 2026-07-18

### Added

- Added `LineReader.TryRead` extension overloads for `FixedArray2` through `FixedArray5`, including custom parse-policy readers.

## [0.1.0] - 2026-07-18

### Added

- Added `FixedArray2<T>` through `FixedArray5<T>` for fixed-size, allocation-conscious value storage.
- Added EditMode coverage for core utilities, parsing, ID pools, and Unity integration.
- Added default-policy wrappers for parsing and fixed-array utilities.

### Changed

- Optimized `TextParser` and improved its fallback parsing behavior.
- Made numeric and date parsing culture-invariant and reduced reflection overhead through AOT-compatible cached dispatch.
- Refined `SingletonBase` and separated editor-only code into its own assembly.

### Fixed

- Fixed `BitArrayIdPool` capacity range validation.
- Fixed enum parsing behavior and compatibility issues in `TextParser`.

[0.3.2]: https://github.com/dlakek/ferry-kit/releases/tag/v0.3.2
[0.3.1]: https://github.com/dlakek/ferry-kit/releases/tag/v0.3.1
[0.3.0]: https://github.com/dlakek/ferry-kit/releases/tag/v0.3.0
[0.2.0]: https://github.com/dlakek/ferry-kit/releases/tag/v0.2.0
[0.1.1]: https://github.com/dlakek/ferry-kit/releases/tag/v0.1.1
[0.1.0]: https://github.com/dlakek/ferry-kit/releases/tag/v0.1.0
