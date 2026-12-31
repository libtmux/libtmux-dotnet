# Changelog

Notable changes to `LibTmux.FSharp`.

Pre-1.0 releases use `0.x.y` alpha versions. The API is not
settled: any release may change or remove exported identifiers, and this
changelog marks each break. Pin an exact version to avoid one. Releases before
0.1.0 were alphas numbered `0.0.0-alpha.N`.

The packages share one version, so every release since this package first
shipped has a section here. Changes that span packages, such as documentation,
CI, tests and release tooling, are in the [main changelog](../../CHANGELOG.md).

## [Unreleased]

### Added

- `OwnedProgram.run` runs a program from a core `ProgramOptions` to its exit
  and removes its session; `OwnedProgram.spawn` returns the owning
  `LibTmux.OwnedProgram`, `OwnedProgram.wait` awaits its exit, and
  `OwnedProgram.withProgram` removes the session when the work returns, raises
  or is cancelled. The `ProgramRun` active pattern matches a `ProgramResult`
  as `Exited` or `Signaled`. A program needs tmux 3.6 or newer, and an older
  server raises `TmuxVersionTooLowException` before a session is created.
  (#174)

### Fixed

### Changed

### Removed

## [0.5.1] — 2026-12-23

No entries for `LibTmux.FSharp`.

## [0.5.0] — 2026-12-20

No entries for `LibTmux.FSharp`.

## [0.4.4] — 2026-12-19

### Added

### Fixed

- Validated `filter` with `ArgumentNullException.ThrowIfNull(filter, nameof filter)`
  in `Query.where` and passed `nameof filter` in `Query.whereUnsafe`. (#313)

### Changed

- Replaced stale "it never started" wording for `PaneRun.NotStarted` in
  `src/LibTmux.FSharp/README.md` with "no start marker was observed". (#313)
- Documented `IncompleteSnapshotException` on `Mirror.startRefreshing`,
  `ArgumentOutOfRangeException` on `Mirror.waitUntil` and
  `Mirror.tryWaitUntil`, and `TmuxVersionTooLowException` on
  `Query.exactlyOne`, `Query.tryExactlyOne`, and `Query.atMostOne`. (#313)
- Fixed the `SendKeysRequest` conversion count in `docs/fsharp/modes.md`
  (39 request types with `ToCommand`, `SendKeysRequest` with
  `ToCommands`), added `Control.watchPanes` to `docs/fsharp/streams.md`,
  keyed `PaneGate` by `(pane.Generation, pane.Id)` in `GuideSnippets.fs`
  and `docs/fsharp/service.md`, and gated the README tour in
  `LibTmux.FSharp.Examples` on tmux 3.4+. (#313)

### Removed

## [0.4.3] — 2026-12-19

### Added

### Fixed

### Changed

- Synced `isNone, isSome` operators for `PaneFields.deadStatus` in
  `docs/fsharp/supported-query-fields.md` and `DescriptorMatrixTests`.
  (#311)
- Documented `TmuxVersionTooLowException` and
  `StaleServerGenerationException` on `Control.enter`,
  `Control.enterSession`, `Control.withSession`, `Mirror.start`, and
  `Mirror.startRefreshing`, and `TmuxUnsupportedOnReleaseException` on
  `Chain.setLayout`. (#311)
- Updated `docs/fsharp/interop.md` (`Server.newOwnedSession`, `Pane.run`,
  `Control.enter*`/`Mirror.start*`), qualified tmux 3.7+ wait
  control-client sharing in `service.md` and `concurrency.md`, tightened
  `TmuxFailure.(|Ran|_|)` wording, and used string interpolation in
  `Queries.fs`. (#311)

### Removed

## [0.4.2] — 2026-12-19

### Added

### Fixed

### Changed

- Documented `TmuxVersionTooLowException` on `Pane.run` (and the tmux 3.4
  floor in `docs/fsharp/getting-started.md`),
  `TmuxUnsupportedOnReleaseException` on `Window.setLayout`, and
  partial-failure semantics on `Session.newWindowWith`. (#309)
- Added `Window.kill` and `Options.set` to the README Build table, added
  `Retry.ifNotSentUnitAfter` to the `docs/fsharp/api.md` quick row, and
  broadened NativeAOT `%A` guidance to structured F# values. (#309)
- Replaced `%A` formatting in the published `Queries`, `ServerFilters`,
  `SendWaitRead`, `ServerLookups`, and `GuideSnippets` examples with
  non-reflective formatting while preserving stdout byte-for-byte. (#309)
- Used `nameof` for parameter names in `Control.cleanupFailure` and
  `Server.tryFindClient`. (#309)

### Removed

## [0.4.1] — 2026-12-19

### Added

### Fixed

- `Control.cleanupFailure` validates `error` with
  `ArgumentNullException.ThrowIfNull`. (#307)
- `Server.tryFindClient` validates `name` synchronously before entering
  its `backgroundTask`. (#307)
- `Key.Ctrl` and `Key.Alt` reject whitespace characters consistently
  with `Key.Named`. (#307)

### Changed

- Updated `src/LibTmux.FSharp/README.md` (quickstart summary, NativeAOT
  `Result` guidance, Find table entries for `Selection.exactlyOne` and
  `Pane.currentCommand`, and CI tmux version wording),
  `docs/fsharp/interop.md`, and `docs/fsharp/api.md` quick row
  (`Retry.ifNotSentUnit`). (#307)
- Updated stale remarks and missing `<exception>` docs across
  `Hierarchy.fsi`, `Library.fsi`, `Query.fsi`, `Control.fsi`, and
  `Spec.fsi`, and removed repeated `printf` boilerplate from `ToString`
  summaries. (#307)
- Replaced `%A` formatting of a `Result` in the `Queries` example
  program with explicit pattern matching. (#307)

### Removed

## [0.4.0] — 2026-12-19

### Added

- `Key` and `Layout` discriminated unions with manual AOT-safe `ToString()`
  and pre-dispatch validation. (#301)
- `Server.newOwnedSession`, `WindowSpec.running`, `Pane.captureVisible`,
  `Retry.ifNotSentUnit`, `Retry.ifNotSentUnitAfter`, `Filter.isNone`, and
  `Filter.isSome`. (#301)

### Fixed

- Rewrote the quickstart to run on tmux 3.3a and newer using the F# facade
  and `Pane.sendAndWait`, instead of requiring tmux 3.7 control mode. (#303)
- Fixed `ServiceShutdown` and `AsyncRun` example snippets to report
  `PaneRun.NotStarted`/`TimedOut` recovery and record
  `TmuxFailure.MayHaveRun` before `TmuxAsync.awaitTask`. (#303)

### Changed

- Updated `ToString()` XML docs on `CaptureState`, `CardinalityError`,
  `SplitSpec`, `WindowSpec`, `SessionSpec`, `WindowPlacementKey`,
  `StreamStep`, and `ScreenSearch` to state the exact rendered output.
  (#303)
- Updated the `LibTmux.FSharp` README task tables, service recovery
  guidance, and NativeAOT `Result` boundary notes, and added a filter
  operator table to `docs/fsharp/filters.md`, so every public F#
  function and active pattern case is named in the guides. (#303)
- Adopted `while!` in `Control.iter`, `[<TailCall>]` on
  `TmuxFailure.unwrap`, and `_.Member` shorthand across source and
  examples; `WindowPlacementKey.ToString` writes `":$"` directly. (#302)
- Extended `LibTmux.FSharp.AotSmoke` to verify direct pattern matching
  on `Result<_, CardinalityError>` for both `Query.exactlyOne` and
  `Selection.exactlyOne` under NativeAOT and trimming. (#302)
- **Breaking (pre-1.0):** Replaced `SplitSize` with `PaneSize` across
  `SplitSpec.Size` and `Pane.resizeTo`. (#301)
- **Breaking (pre-1.0):** Replaced string parameters in place with typed
  unions: `Pane.pressKey` takes `Key`; `Window.selectLayout` is renamed
  `Window.setLayout` and takes `Layout`; `Chain.arrange` is renamed
  `Chain.setLayout` and takes `Layout`. (#301)
- **Breaking (pre-1.0):** Renamed `Session.createWindowNamed` to
  `Session.newWindowNamed` and `Session.newWindowFromSpec` to
  `Session.newWindowWith`. (#301)
- `Query.fs` stores typed constant writers on `Field<'T, 'Value>`, removing
  boxed `Nodes.constant` dispatch with byte-identical `QueryDocument`
  output. (#301)

### Removed

## [0.3.3] — 2026-12-19

### Added

### Fixed

- `Mirror.tryWaitUntil` maps only owned deadline expiry (`null` from
  `ServerMirror.WaitForMatchAsync`) to `None`, propagating predicate
  timeouts and foreign cancellation. (#297)
- `Retry.ifNotSent` and `Retry.ifNotSentAfter` check
  `cancellationToken.ThrowIfCancellationRequested()` before each attempt,
  never invoking callbacks when pre-cancelled. (#298)
- `AsyncCleanup.run` preserves nested cleanup failures in
  inner-then-outer order as an `AggregateException` under
  `Control.cleanupFailure` instead of overwriting the inner failure. (#298)
- `PaneRun` checks `TimedOut` ahead of missing `Started`, so a timed-out
  command whose begin marker scrolled off no longer classifies as
  `NotStarted`. (#295)
- `Chain.sendLine` throws `ArgumentNullException` for a `null` line
  instead of appending a bare Enter, and `Selection.exactlyOne` throws
  `ArgumentNullException` for a `null` sequence. (#296)

### Changed

### Removed

## [0.3.2] — 2026-12-19

No entries for `LibTmux.FSharp`.

## [0.3.1] — 2026-12-19

### Added

- `Session.newWindowFromSpec`, `Pane.splitWith`, `Window.resizeTo`, and
  `Pane.resizeTo` add native F# wrappers over `WindowSpec`, `SplitSpec`, and
  `TmuxSize`. (#266)

### Fixed

### Changed

- `Hierarchy.fsi` documents why full-flag operations accept core request
  records as escape hatches. (#266)

### Removed

## [0.3.0] — 2026-12-19

No entries for `LibTmux.FSharp`.

## [0.2.1] — 2026-12-19

`0.2.0` was tagged without publishing; its changes ship in `0.2.1`.

### Changed

- `src/LibTmux.FSharp/README.md` removes duplicate `<!-- libtmux-logo -->`
  wrapper blocks. (#285)

### Removed

## [0.2.0] — 2026-12-19

### Added

- `Selection.tryExactlyOne` and `Selection.atMostOne` for NativeAOT-safe
  single-match selection over ordinary sequences. (#281)
- `Control.tryParseNotification` returning `TmuxNotification option`. (#277)
- `Server.tryFindSessionByName`, `Session.createWindowNamed`, `Pane.sendEnter`,
  and `Options.tryGetRaw`, `Options.setRaw`, `Options.unset`. (#276)

### Fixed

### Changed

- `LibTmux.FSharp`: enabled `<IsTrimmable>true</IsTrimmable>` and
  `<IsAotCompatible>true</IsAotCompatible>`, and added explicit `ToString()`
  overrides on `CardinalityError`, `CaptureState<'T>`, `WindowPlacementKey`,
  `ScreenSearch`, and `StreamStep<'State>`. (#281)
- `Server.newSession` maps `SplitSize` directly to `TmuxSize`. (#277)

### Removed

## [0.1.4] — 2026-12-18

No entries for `LibTmux.FSharp`.

## [0.1.3] — 2026-12-18

### Fixed

- `Window.panes` preserves the linked window placement index when querying a
  window linked at multiple indices in the same session. (#270)

### Changed

### Removed

## [0.1.2] — 2026-11-29

No entries for `LibTmux.FSharp`.

## [0.1.1] — 2026-11-01

No entries for `LibTmux.FSharp`.

## [0.1.0] — 2026-10-25

No entries for `LibTmux.FSharp`.

## [0.0.0-alpha.24] — 2026-10-25

No entries for `LibTmux.FSharp`.

## [0.0.0-alpha.23] — 2026-10-24

No entries for `LibTmux.FSharp`.

## [0.0.0-alpha.22] — 2026-10-19

No entries for `LibTmux.FSharp`.

## [0.0.0-alpha.21] — 2026-10-11

No entries for `LibTmux.FSharp`.

## [0.0.0-alpha.20] — 2026-10-04

No entries for `LibTmux.FSharp`.

## [0.0.0-alpha.19] — 2026-10-04

### Added

- `LibTmux.FSharp.Pane.sendLine`, `Pane.sendText` and `Pane.pressKey` type a
  line, type text, and press one key by its tmux name, without building a
  `SendKeysRequest`. (#53)
- `LibTmux.FSharp.PaneRun.Exited`, `Ended`, `NotStarted` and `TimedOut` match
  how a `Pane.run` ended, and `PaneWait.Found`, `Printed`, `Stopped`, `TimedOut`
  and `Ended` how a wait did, so a match that leaves an ending out draws a
  compiler warning. (#53)
- `LibTmux.FSharp.SessionSpec.running` describes a session whose one window
  runs a command, for `Server.newSession`. (#53)
- `LibTmux.FSharp.Session.rename`, `kill` and `newWindow`, `Window.rename`,
  `select`, `kill`, `selectLayout`, `resize` and `move`, and `Pane.select`,
  `kill`, `setTitle`, `resize`, `swap`, `respawn` and `clearHistory` act on a
  handle at the end of a pipe, one for each session, window and pane
  operation the MCP server offers, without naming the token as the core
  methods' optional parameters require. (#53)
- `LibTmux.FSharp.TmuxAsync.awaitTask` and `awaitUnitTask` await a call in an
  `async` workflow and raise a tmux client cancelled after it may have acted as
  itself, so `TmuxFailure.MayHaveRun` still matches it where `Async.AwaitTask`
  raises a bare `TaskCanceledException`. (#53)
- `LibTmux.FSharp.PaneWatch.Output`, `Paused`, `Continued`, `Dropped`, `Gone`
  and `Exited` match what `Control.watchPane` and `Control.watchPanes` yield,
  so a match that leaves out a loss report draws a compiler warning. (#53)
- `LibTmux.FSharp.Mirror.tryWaitUntil` returns `None` when no view matches in
  time, where `Mirror.waitUntil` raises. (#53)
- `LibTmux.FSharp.Retry.ifNotSentAfter` retries unsent work after each of a
  list of delays, for a server still starting. (#53)
- `LibTmux.FSharp.Server.createOwned` and `Server.connect` start and attach to
  a server without qualifying the core `LibTmux.Server` type. (#53)

### Fixed

- The `LibTmux.FSharp.TmuxFailure` patterns match a failure that
  `Async.AwaitTask` or `Task.Wait` wrapped in an `AggregateException`. In an
  `async` workflow they matched nothing, so a command that may have run fell
  through to whatever caught the rest. (#53)

### Changed

- **`LibTmux.FSharp.SplitSpec.Size` is a `SplitSize option`.** A string read
  as cells, or with a percent sign as a share, became `SplitSize.Cells` and
  `SplitSize.Percent`: write `Some(SplitSize.Percent 50)` for `Some "50%"`
  and `Some(SplitSize.Cells 20)` for `Some "20"`. `Server.newSession` raises
  `ArgumentOutOfRangeException` for fewer than one cell or a share outside 1
  to 100 before it creates anything. (#53)

## [0.0.0-alpha.18] — 2026-10-03

### Added

- `LibTmux.FSharp.Server` adds `tryFindSession`, `tryFindWindow`, and
  `tryFindClient`. Lookups return `None` for absent objects and propagate
  read errors and cancellation.
- `LibTmux.FSharp` reads every level through one query shape.
  `Server.sessions`, `Server.windows`, `Server.panes`, `Server.clients`,
  `Session.windows`, `Session.panes` and `Window.panes` return a `Query<'T>`;
  `Query.where`, `Query.showing` and `Query.whereUnsafe` narrow it, and
  `Query.list`, `Query.exactlyOne`, `Query.tryExactlyOne` and
  `Query.atMostOne` read it. Building a query reads nothing. (#51)
- `Query.list` passes a typed filter to tmux's `-f` where tmux can evaluate
  it, then rechecks every row, so a listing reads only rows that can match.
  Client listings are narrowed from tmux 3.4. (#51)
- `Query.atMostOne` returns `None` only when nothing matched and raises on
  several, for finding an object or creating it. Under NativeAOT, read one
  row with it or `Query.tryExactlyOne`: FSharp.Core formats the `Result`
  from `Query.exactlyOne` through `printf`, which NativeAOT publication
  rejects. (#51)
- `LibTmux.FSharp.Filter` adds `ne`, `eqIgnoreCase`, `startsWithIgnoreCase`,
  `endsWith`, `endsWithIgnoreCase`, `contains`, `containsIgnoreCase`,
  `matches`, `matchesIgnoreCase`, `lt`, `le`, `gt`, `ge` and `notOneOf`.
  (#51)
- `Query.showing` and `LibTmux.FSharp.Pane.findOnScreen` search a pane's
  visible rows with tmux's own search, as `find-window -C` does. (#51)
- `LibTmux.FSharp.Pane` adds `sendAndWait`, `sendAndWaitFor`, `waitForText`,
  `waitFor`, `waitUntil` and `run`. (#51)
- `LibTmux.FSharp.Server.newSession` creates a session described by
  `SessionSpec`, `WindowSpec` and `SplitSpec` records. (#51)
- `LibTmux.FSharp.Chain` runs a pipeline of named steps, `newWindow`,
  `splitLeftRight`, `splitTopBottom`, `sendLine` and `arrange`, in one tmux
  call. (#51)
- `LibTmux.FSharp.TmuxFailure` matches a failure as `NotSent`, `Ran` or
  `MayHaveRun`, and `Retry.ifNotSent` repeats an operation only when nothing
  it sent reached tmux. (#51)

### Fixed

- `LibTmux.FSharp` loads in a project built with the .NET 8 SDK, where it
  failed with `FileNotFoundException`. It now requires FSharp.Core 8.0.100 or
  later. (#51)
- `LibTmux.FSharp` task functions no longer resume on the caller's
  `SynchronizationContext`, so blocking on one from a UI thread cannot
  deadlock. (#51)

### Changed

- `Filter.oneOf`, `Filter.anyOf` and `Filter.allOf` accept an empty list:
  `oneOf []` and `anyOf []` match nothing, and `allOf []` matches everything.
  (#51)
- `Query.matching` and `Filter.toPredicate` no longer require unreferenced
  code, so trimmed and NativeAOT applications can call them. (#51)

### Removed

- **`LibTmux.FSharp.Server.listPanes` is removed.** Use
  `server |> Server.panes |> Query.list ct`. (#51)
- **`LibTmux.FSharp.Query.matchingWithCancellation` is removed.** Use
  `Query.matching`, or `Filter.toPredicate` in a sequence the caller can stop.
  (#51)
- **`LibTmux.FSharp.Control.iterEvents` and `foldEventsWhile` are removed.**
  Use `Control.events` with `Control.iter` or `Control.foldWhile`, which take
  any `IAsyncEnumerable`. (#51)

## [0.0.0-alpha.17] — 2026-09-27

### Added

- `LibTmux.FSharp` adds curried task helpers, typed portable filters,
  option-valued lookups and cardinality results over existing `LibTmux`
  handles and snapshots. It pins the matching `LibTmux` version;
  `Selection.exactlyOne` is unsupported under NativeAOT. (#35)

[Unreleased]: https://github.com/libtmux/libtmux-dotnet/compare/v0.5.1...HEAD
[0.5.1]: https://github.com/libtmux/libtmux-dotnet/compare/v0.5.0...v0.5.1
[0.5.0]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.4...v0.5.0
[0.4.4]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.3...v0.4.4
[0.4.3]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.2...v0.4.3
[0.4.2]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.1...v0.4.2
[0.4.1]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/libtmux/libtmux-dotnet/compare/v0.3.3...v0.4.0
[0.3.3]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.3
[0.3.2]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.2
[0.3.1]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.1
[0.3.0]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.0
[0.2.1]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.2.1
[0.2.0]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.2.0
[0.1.4]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.4
[0.1.3]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.3
[0.1.2]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.2
[0.1.1]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.1
[0.1.0]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.0
[0.0.0-alpha.24]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.24
[0.0.0-alpha.23]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.23
[0.0.0-alpha.22]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.22
[0.0.0-alpha.21]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.21
[0.0.0-alpha.20]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.20
[0.0.0-alpha.19]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.19
[0.0.0-alpha.18]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.18
[0.0.0-alpha.17]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.17
