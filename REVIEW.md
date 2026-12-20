# Code and architecture review (`libtmux/libtmux-dotnet`)

Posture: `experimental` (pre-1.0 C# and F# packages for tmux targeting `net10.0`
and `net11.0`; align observable semantics, target resolution, capability
contracts, and error taxonomy with the libtmux ports documented at
[libtmux.org](https://libtmux.org) while expressing APIs in native .NET
idioms).

[Posture](https://github.com/libtmux/.github/blob/HEAD/CONTRIBUTING.md#posture)
defines `experimental`, `stable` and `private`.

Review the complete change against `<base>`, including untracked files. Report
all findings in one pass without editing files. Follow
[writing rules](.github/WRITING.md), [MCP rules](src/LibTmux.Mcp/AGENTS.md),
and the organization
[AI policy](https://github.com/libtmux/.github/blob/HEAD/AI_POLICY.md).

## 1. Layer ownership

| Layer | Projects and paths | Owns | Must not own |
| --- | --- | --- | --- |
| Core C# domain and transport | `src/LibTmux`, `src/LibTmux.Analyzers` | `Server`, `Session`, `Window`, `Pane`, immutable snapshots, `QueryPlan<T>`, command chains, `-C` control-mode client/notifications, `TmuxCapabilities`, `LibTmuxException`, and bundled Roslyn analyzer (`LIBTMUX001`, `LIBTMUX002`) packed in `LibTmux.nupkg` | YAML workspace schemas, MCP tool definitions, raw `TmuxVersion.Parse` gates outside `TmuxCapabilities`, or fixed `Task.Delay` polling |
| Language, codec, and DI surfaces | `src/LibTmux.FSharp`, `src/LibTmux.Psmux`, `src/LibTmux.Query.Json`, `src/LibTmux.Extensions.DependencyInjection` | Idiomatic F# bindings (`Query`, `Server.createOwned`, `PublicAPI.json`), bounded Windows/WSL psmux query facade, trim/NativeAOT-safe JSON query serialization, and `IServiceCollection` registration | Duplicated tmux wire parsing or reflection breaks under trimming and NativeAOT |
| Outer applications | `src/LibTmux.Workspace`, `src/LibTmux.Workspace.Cli`, `src/LibTmux.Mcp` | Declarative YAML session builder, `tmux-workspace` CLI, and detached-safe `libtmux-mcp` stdio server (`ignore-size` session-refcounted watches) | Raw `tmux` subprocess workarounds for missing `LibTmux` APIs or modal interactive client UIs in `LibTmux.Mcp` |
| Testing, engineering, and gates | `src/LibTmux.Testing`, `eng/LibTmux.Engineering`, `eng/mcp-swap`, `eng/dotnet/`, `tests/`, `examples/`, `benchmarks/`, `scripts/` | `/tmp/libtmux-dotnet-test` (`tmux -L` / `-S` with `-f /dev/null`) sandbox lifecycle, compiler API inventory, NuGet archive inspection, `PackageConsumer`/`AotSmoke` suites, anchored snippets, and locked Python checks | Touching ambient `TMUX` servers, `pkill tmux`, `/tmp/tmux-$UID`, or socket roots exceeding the 29-byte path budget |

### Co-versioned internal seams

Four sibling packages carry `InternalsVisibleTo` access to `LibTmux`:
`LibTmux.FSharp` (query AST, interpreter, and placement helpers),
`LibTmux.Psmux` (dialect profile, command runner, and connection endpoint
hooks), `LibTmux.Query.Json` (query descriptor and AST codecs), and
`LibTmux.Mcp` (streaming and runner internals). `LibTmux.Psmux` scopes
`CA1416` to its four Windows-facing query wrappers rather than weakening
`LibTmux`'s `UnsupportedOSPlatform("windows")` guards. `LibTmux.Testing` depends only
on the public API.

### Changing the map

Do not `BLOCK` against `<base>:REVIEW.md`'s prior owner row when a pull request
migrates an invariant cleanly to a single owner, updates callers,
`PublicAPI.*.txt` / `PublicAPI.json` and `docs/public-api.json` (when public
declarations move), tests, and `REVIEW.md` in the same diff, and states the old
and new owner in the pull request description. Weigh any boundary-adapter or
ownership-transfer counter-case before blocking on placement.

### Rejected here

- **Caller workarounds in `src/LibTmux.Mcp` or `src/LibTmux.Workspace*`**:
  extend `src/LibTmux` (and `src/LibTmux.FSharp` where parallel) when consumer
  packages need a tmux capability, and check C#, F#, trimming, and NativeAOT
  surfaces together.
- **Nullability, analyzer, or version-gate shortcuts**: keep `Nullable`,
  `TreatWarningsAsErrors`, `CS1591`, and `PublicApiAnalyzers` clean without
  `#pragma warning disable`, `[SuppressMessage]`, empty `catch` blocks, or
  ad-hoc `TmuxVersion.Parse` comparisons bypassing `TmuxCapabilities` and
  `docs/parity/version-deltas.json`.
- **Control-mode and subprocess lifecycle hazards**: check split-frame reads,
  octal escape decoding, `%begin`/`%end`/`%error` pairing, `ignore-size` on
  control watches, child process cleanup, and `CancellationToken` propagation.
  Reject fixed `Task.Delay` loops where wait helpers, format queries, or `%end`
  notifications provide deterministic readiness.
- **Unsandboxed tmux servers or capability-claim drift**: live tests must run
  inside `/tmp/libtmux-dotnet-test` (`tmux -L` / `-S` with `-f /dev/null`,
  `TMUX` and `LIBTMUX_SOCKET*` cleared) and exit without leaked servers.
  `README.md`, package READMEs, and `capabilities.json` may claim only
  implemented, tested features; reject Python-era instructions
  (`## Python typing`).
- **Silent partial multi-step failure**: when a command chain, workspace build,
  or batch MCP tool spans multiple side effects, verify what state persisted if
  step `N` fails and what `LibTmuxException` reaches callers before retry.

## 2. Regression baseline and decision

1. For bug fixes and behavioral changes, reproduce the failure on `<base>`
   against a real isolated tmux server rather than a mocked owner. When a
   follow-up commit fixes a defect introduced earlier in the same open pull
   request that did not exist on `<base>`, cite `<pre_fix_head>` and prove the
   regression test fails there.
2. Verify that restoring modified non-test `.cs`/`.fs` files and removing newly
   added production `.cs`/`.fs` files makes the new test fail for the expected
   reason, then restore production files and pass `dotnet format`, `dotnet
   build --warnaserror`, `dotnet test`, and `scripts/run_checks.py`. Track any
   temporary upstream workaround in `.github/workarounds.toml` when introduced.
3. Emit `BLOCK` or `NO FINDINGS` (plus optional non-blocking `NOTE` items).
   Every `BLOCK` must cite the file and broken rule or failing input, and state
   a concrete test, command, or code observation that would prove the finding
   wrong.

## 3. Verdict

These rules decide which findings block.

- **Base run**: A finding that code misbehaves shows its check run on `<base>`
  and on the change, with one line of output from each.
- **Existing and separate**: Behavior `<base>` already has does not block.
  Report it as a `NOTE`, unless the change adds a promise the behavior breaks;
  then the broken promise is the finding.
- **Unverified**: A gate nobody ran is unverified. Name the command that would
  run it. It holds the merge until someone runs it, and it does not make the
  verdict `BLOCK`.
- **Behavior defects**: A behavior defect blocks when a caller can reach it in
  a supported environment, or when it breaks a promise in the pull request
  description, a docstring, help text or the changelog. Otherwise it is a
  `NOTE`.
- **Checks and claims**: A weakened check, a rule written in a second place and
  a behavior claimed as tested with no test that bites block whether or not a
  caller reaches them.
