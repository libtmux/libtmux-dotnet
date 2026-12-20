# Agent instructions

Follow the existing project conventions and keep changes narrowly scoped to
what was asked for.

## Change discipline

These apply to every change, whatever it touches:

- Make the smallest coherent change that solves the verified problem. Keep
  unrelated cleanup out of it.
- Reuse an existing file, helper, API, or test before adding a new one.
- Keep a new type or member internal until a caller outside the assembly needs
  it. PublicApiAnalyzers owns declaration baselines; compiler metadata supplies
  documentation identities and project policy checks.
- Add a file only for a durable boundary — a distinct responsibility or
  independent reuse — not for a single-use helper or a one-line re-export.
- A passing gate is evidence only once it has been shown capable of failing.
  Pair a new test with a deliberate break that proves it bites.

## Which policy applies

This file routes; it does not restate. Read the one that governs the change
being made:

- For changes to documentation or user-facing prose — `README.md`,
  `CHANGELOG.md` (the root file and the one beside each package), release
  notes, commit messages, CLI and help text, error messages, XML documentation,
  or source comments — follow
  [`.github/WRITING.md`](.github/WRITING.md).
- Support scripts: what may stay, their language, layout and checks:
  [`.github/SCRIPTS.md`](.github/SCRIPTS.md). It gives the commands that run
  `scripts/run_checks.py`: format, lint, types and tests.
- For building, testing, the gates, pull requests, and releases, follow
  [`.github/CONTRIBUTING.md`](.github/CONTRIBUTING.md).
- Design, planning, and pull request review decisions: [REVIEW.md](REVIEW.md).
- To report a vulnerability, open a private
  [GitHub security advisory](https://github.com/libtmux/libtmux-dotnet/security/advisories/new).

Each is the single home for its subject. Where a rule appears to be stated
twice, the file listed above governs.

## .NET typing and error handling

Express C# and F# contracts with `Nullable` reference types enabled, immutable
records and discriminated unions, and `PublicApiAnalyzers` / `PublicAPI.json`
baselines while matching the observable tmux semantics the ports document at
[libtmux.org](https://libtmux.org) across `net10.0`, `net11.0`, trimming, and
NativeAOT. Accept `CancellationToken` on asynchronous `Task<T>`,
`ValueTask<T>`, and `IAsyncEnumerable<T>` operations, and route
version-dependent checks through `TmuxCapabilities` rather than raw
`TmuxVersion.Parse` comparisons.

Surface tmux and validation failures through typed `LibTmuxException`
subclasses with complete, actionable messages. Do not swallow exceptions in
empty `catch` blocks, widen typed contracts to `object`, mask unverified nulls
with `!`, or add `#pragma warning disable` or `[SuppressMessage]` to silence
`TreatWarningsAsErrors`, `CS1591`, Roslyn analyzer, or AOT/trimming diagnostics.
