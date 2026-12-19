# Filters with LibTmux.FSharp

A `Filter<'T>` describes a condition over sessions, windows, panes or clients,
built from the fields in [supported query fields](supported-query-fields.md).
`Query.where` hands it to tmux and rechecks every row tmux returns; see
[queries](queries.md). `Query.matching` and `Filter.toPredicate` apply the same
filter to objects you already hold, which is what this page covers.

## At a glance

Each binding's annotation is the type the compiler checks.

<!-- fsharp-snippet: FilterAtAGlance -->
```fsharp
open System.Collections.Generic
open LibTmux
open LibTmux.FSharp

let filterShapes (panes: Pane list) (capturedSessions: Session list) =
    // A filter is a value; building one makes no tmux call.
    let editor: Filter<Pane> =
        PaneFields.currentCommand |> Filter.oneOf [ "nvim"; "vim" ]

    // The same filter applies to objects already in hand.
    let editors: IReadOnlyList<Pane> = panes |> Query.matching editor
    let isEditor: Pane -> bool = Filter.toPredicate editor
    let firstEditor: Pane option = panes |> List.tryFind isEditor

    // A relation filter reads captured children; its document says how deep.
    let hasEditor: Filter<Session> =
        editor |> Filter.any WindowFields.panes |> Filter.any SessionFields.windows

    let depth: SnapshotDepth = (Filter.toDocument hasEditor).RequiredSnapshotDepth

    let withEditor: IReadOnlyList<Session> =
        capturedSessions |> Query.matching hasEditor

    editors, firstEditor, depth, withEditor
```
<!-- endfsharp-snippet -->

## Operators

Every `Filter` constructor builds a validated `Filter<'T>` without calling
tmux. String operators compare ordinally (`IgnoreCase` variants use ordinal
case-insensitive comparison).

| Operator | Signature shape | Matches |
| --- | --- | --- |
| `Filter.eq` | `value -> field -> Filter<'T>` | Field equals constant (handles `null` strings and `option` values). |
| `Filter.ne` | `value -> field -> Filter<'T>` | Field does not equal constant. |
| `Filter.eqIgnoreCase` | `value -> string field -> Filter<'T>` | String equals constant ignoring case. |
| `Filter.isNull` | `string field -> Filter<'T>` | Captured null string (throws on uncaptured field). |
| `Filter.isNone` | `option field -> Filter<'T>` | Option field with no value (such as a running pane's `deadStatus`). |
| `Filter.isSome` | `option field -> Filter<'T>` | Option field carrying a value (such as a dead pane's `deadStatus`). |
| `Filter.startsWith` / `Filter.startsWithIgnoreCase` | `prefix -> string field -> Filter<'T>` | String starts with prefix. |
| `Filter.endsWith` / `Filter.endsWithIgnoreCase` | `suffix -> string field -> Filter<'T>` | String ends with suffix. |
| `Filter.contains` / `Filter.containsIgnoreCase` | `text -> string field -> Filter<'T>` | String contains substring. |
| `Filter.matches` / `Filter.matchesIgnoreCase` | `pattern -> string field -> Filter<'T>` | Culture-invariant .NET regex (max 1024 chars, 1s timeout). |
| `Filter.lt` / `Filter.le` / `Filter.gt` / `Filter.ge` | `value -> int field -> Filter<'T>` | Numeric comparison (`<`, `<=`, `>`, `>=`). |
| `Filter.oneOf` / `Filter.notOneOf` | `values list -> field -> Filter<'T>` | Membership / exclusion (`[]` matches nothing / everything). |
| `Filter.allOf` / `Filter.anyOf` | `filters list -> Filter<'T>` | Conjunction / disjunction (`[]` matches everything / nothing). |
| `Filter.negate` | `filter -> Filter<'T>` | Logical negation. |
| `Filter.any` / `Filter.all` / `Filter.none` | `relation -> child filter -> Filter<'Parent>` | Quantifiers over captured child relations. |
| `Filter.toDocument` / `Filter.toPredicate` | `filter -> QueryDocument / ('T -> bool)` | Serialized portable document or cached local predicate. |

## Captured objects and relations

Use a listing for scalar predicates, such as matching a session name.
Capture child relations before applying a predicate that traverses them.
This program compares a native F# predicate with a portable filter, finds
the session containing a particular pane, and selects control clients.

```console
$ dotnet run \
    --project examples/LibTmux.FSharp.Examples/LibTmux.FSharp.Examples.fsproj \
    --configuration Release \
    --framework net10.0 \
    -p:ExampleProgram=ServerFilters
```

<!-- fsharp-snippet: ServerFilters -->
```fsharp
open System
open System.IO
open System.Threading
open LibTmux
open LibTmux.FSharp

let runAsync () =
    task {
        use deadline = new CancellationTokenSource(TimeSpan.FromSeconds 10.)
        let token = deadline.Token

        let socketRoot = Directory.CreateTempSubdirectory "libtmux-example-"

        use _cleanup =
            { new IDisposable with
                member _.Dispose() = socketRoot.Delete true
            }

        let options =
            ServerConnectionOptions(
                SocketPath = Path.Combine(socketRoot.FullName, "tmux.sock"),
                ConfigurationFile = "/dev/null"
            )

        use! owned = options |> Server.createOwned token

        use! demo =
            owned.Value
            |> Server.newOwnedSession
                token
                { SessionSpec.named "demo" with
                    Windows = [ WindowSpec.running "shell" "/bin/sh" ]
                }

        use! _worker =
            owned.Value
            |> Server.newOwnedSession
                token
                { SessionSpec.named "worker" with
                    Windows = [ WindowSpec.running "jobs" "/bin/sh" ]
                }

        let server = owned.Value
        let! sessions = server |> Server.sessions |> Query.list token

        let nativeMatches =
            sessions
            |> Seq.filter (fun session -> session.Name.StartsWith("de", StringComparison.Ordinal))
            |> Seq.toList

        let portableMatches =
            sessions |> Query.matching (Filter.startsWith "de" SessionFields.name)

        let! windows = server |> Server.windows |> Query.list token

        let matchingWindows =
            windows |> Query.matching (Filter.eq "shell" WindowFields.name)

        let! captured = server |> Server.capture token SnapshotDepth.Panes

        let demoSession =
            captured.Sessions |> Seq.find (fun session -> session.Id = demo.Value.Id)

        let demoPane = demoSession.Windows |> Seq.collect _.Panes |> Seq.exactlyOne

        let paneFilter = Filter.eq demoPane.Id PaneFields.id
        let matchingPanes = captured.Panes |> Query.matching paneFilter

        let hasDemoPane =
            paneFilter |> Filter.any WindowFields.panes |> Filter.any SessionFields.windows

        let matchingParents = captured.Sessions |> Query.matching hasDemoPane

        use! _control = server |> Control.enter token
        let! clients = server |> Server.clients |> Query.list token

        let controlClients =
            clients |> Query.matching (Filter.eq true ClientFields.controlMode)

        let names (sessions: seq<LibTmux.Session>) =
            "["
            + (sessions |> Seq.map (fun s -> $"\"{s.Name}\"") |> String.concat "; ")
            + "]"

        let windowNames =
            "["
            + (matchingWindows |> Seq.map (fun w -> $"\"{w.Name}\"") |> String.concat "; ")
            + "]"

        printfn "native: %s" (names nativeMatches)
        printfn "portable: %s" (names portableMatches)
        printfn "windows: %s" windowNames
        printfn "panes: %d" matchingPanes.Count
        printfn "parents: %s" (names matchingParents)
        printfn "control clients: %d" controlClients.Count
    }

runAsync().GetAwaiter().GetResult()
```
<!-- endfsharp-snippet -->

It prints:

<!-- fsharp-output: ServerFilters -->
```text
native: ["demo"]
portable: ["demo"]
windows: ["shell"]
panes: 1
parents: ["demo"]
control clients: 1
```
<!-- endfsharp-output -->

The native and portable session predicates agree on `demo`. The other filters
select the `shell` window, its pane, the pane's parent session, and the one
control client the program opened.

[`Query.matching`](../fsharp-reference/reference/libtmux-fsharp-query.md#matching)
materializes its result locally. It preserves input order and placement
multiplicity, and sends no tmux format filter.

A filter is an F# value; building one makes no tmux call:

<!-- fsharp-snippet: RelationFilter run -->
```fsharp run
open LibTmux.FSharp

let sessionsWithCommands commands =
    Filter.oneOf commands PaneFields.currentCommand
    |> Filter.any WindowFields.panes
    |> Filter.any SessionFields.windows

let editorFilter = sessionsWithCommands [ "nvim"; "vim" ]

printfn "capture depth: %s" ((Filter.toDocument editorFilter).RequiredSnapshotDepth.ToString())
```
<!-- endfsharp-snippet -->

This prints `capture depth: Panes`: the filter matches sessions containing an
editor pane, so it needs panes captured. Capture to the filter document's
`RequiredSnapshotDepth` before matching relations. Uncaptured relationships
raise `IncompleteSnapshotException`.

Only descriptors in [supported query fields](supported-query-fields.md) are
portable. Window placement and parent links are ordinary captured-object data
for native F# predicates.
