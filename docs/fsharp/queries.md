# Queries with LibTmux.FSharp

Describe a listing with `Server.sessions`, `Server.windows`, `Server.panes`,
`Server.clients`, `Session.windows`, `Session.panes` or `Window.panes`, narrow
it with `Query.where`, `Query.showing` or `Query.whereUnsafe`, and read it with
`Query.list`, `Query.exactlyOne`, `Query.atMostOne` or `Query.tryExactlyOne`.
tmux drops rows that cannot match before they are read, and every row is
rechecked against the portable filter. Use `Seq.filter` for application
predicates over objects you already hold, and [filters](filters.md) to apply a
portable filter to captured objects and their relations.

`Query.atMostOne` returns `None` only when nothing matched and raises when
several did, so it suits finding an object or creating it when absent;
`Query.tryExactlyOne`, like FSharp.Core's `Seq.tryExactlyOne`, returns `None`
for both. `Query.exactlyOne` returns `Result<_, CardinalityError>`, which works
under NativeAOT and trimming when matched directly (avoid reflective
`printf`/`%A` formatting on structured F# values, which triggers `IL3050`/`IL2060`
in `FSharp.Core/printf.fs`); use `Query.atMostOne` or `Query.tryExactlyOne` when
option semantics are preferred.

These complete programs require .NET 10 or 11 and tmux on Linux or macOS.
Run the commands from this repository's root. Each block can also replace
`Program.fs` in a console project referencing this revision of
`LibTmux.FSharp`. Each program runs the first `tmux` on `PATH`; set
`ServerConnectionOptions.TmuxBinaryPath` to run another.

Each program creates a uniquely named server. Its `use!` bindings dispose
the control clients, sessions, and server when the task finishes or fails.
Your existing tmux sessions are unaffected.

## At a glance

Each binding is one task; its annotation is the type the compiler checks.

<!-- fsharp-snippet: QueryAtAGlance -->
```fsharp
open System.Collections.Generic
open System.Threading
open LibTmux
open LibTmux.FSharp

let queryShapesAsync (ct: CancellationToken) (server: Server) (session: Session) (held: Pane list) =
    task {
        // Describing a listing reads nothing.
        let named =
            server
            |> Server.sessions
            |> Query.where (SessionFields.name |> Filter.startsWith "bu")

        let! (all: IReadOnlyList<Session>) = named |> Query.list ct
        let! (one: Result<Session, CardinalityError>) = named |> Query.exactlyOne ct
        let! (maybe: Session option) = named |> Query.tryExactlyOne ct
        let! (atMost: Session option) = named |> Query.atMostOne ct
        let! (inSession: IReadOnlyList<Pane>) = session |> Session.panes |> Query.list ct

        let! (showingError: IReadOnlyList<Pane>) =
            server
            |> Server.panes
            |> Query.showing (ScreenSearch.Text "ERROR:")
            |> Query.list ct

        let! (withTail: IReadOnlyList<Session>) =
            server
            |> Server.sessions
            |> Query.where (WindowFields.name |> Filter.eq "tail" |> Filter.any SessionFields.windows)
            |> Query.list ct

        let! (active: IReadOnlyList<Pane>) =
            server
            |> Server.panes
            |> Query.whereUnsafe (UnsafeTmuxFilter "#{pane_active}")
            |> Query.list ct

        // Objects already in hand are filtered locally.
        let editors: IReadOnlyList<Pane> =
            held
            |> Query.matching (PaneFields.currentCommand |> Filter.oneOf [ "nvim"; "vim" ])

        return all, one, maybe, atMost, inSession, showingError, withTail, active, editors
    }
```
<!-- endfsharp-snippet -->

## Query every level the same way

This program creates a `build` session and a `logs` session whose pane prints
an error. It filters sessions by name and by a window they contain, confines a
query to one session and one window, finds the pane showing the error, and
passes a raw tmux filter through. A filter that reads a relation captures only
the sessions tmux keeps.

```console
$ dotnet run \
    --project examples/LibTmux.FSharp.Examples/LibTmux.FSharp.Examples.fsproj \
    --configuration Release \
    --framework net10.0 \
    -p:ExampleProgram=Queries
```

<!-- fsharp-snippet: Queries -->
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

        let! build =
            owned.Value
            |> Server.newSession
                token
                { SessionSpec.named "build" with
                    Windows = [ WindowSpec.running "make" "/bin/sh" ]
                }

        let! _ =
            owned.Value
            |> Server.newSession
                token
                { SessionSpec.named "logs" with
                    Windows = [ WindowSpec.running "tail" "printf 'ERROR: disk full\\n'; exec sleep 60" ]
                }

        let server = owned.Value

        let! logs =
            server
            |> Server.sessions
            |> Query.where (SessionFields.name |> Filter.eq "logs")
            |> Query.list token

        let! logPane = logs[0] |> Session.panes |> Query.list token

        let! logged = logPane[0] |> Pane.waitForText token (TimeSpan.FromSeconds 5.) "ERROR:"


        // tmux narrows each listing itself; every row is then rechecked.
        let! named =
            server
            |> Server.sessions
            |> Query.where (SessionFields.name |> Filter.startsWith "bu")
            |> Query.exactlyOne token

        // A relation filter reads only the sessions whose windows can match.
        let! tailing =
            server
            |> Server.sessions
            |> Query.where (WindowFields.name |> Filter.eq "tail" |> Filter.any SessionFields.windows)
            |> Query.list token

        // Session and window scopes use the same functions.
        let! make =
            build
            |> Session.windows
            |> Query.where (WindowFields.name |> Filter.eq "make")
            |> Query.tryExactlyOne token

        // tryExactlyOne is None when no window, or several, matched.
        let! makePanes =
            task {
                match make with
                | Some window ->
                    let! panes = window |> Window.panes |> Query.list token
                    return Some panes.Count
                | None -> return None
            }

        // tmux searches each pane's visible rows, as find-window does.
        let! showingErrors =
            server
            |> Server.panes
            |> Query.showing (ScreenSearch.Text "ERROR:")
            |> Query.list token

        let! errorRow =
            showingErrors[0] |> Pane.findOnScreen token (ScreenSearch.Text "disk full")

        // A raw tmux filter is the escape hatch; nothing rechecks it.
        let! active =
            server
            |> Server.panes
            |> Query.whereUnsafe (UnsafeTmuxFilter "#{pane_active}")
            |> Query.list token

        // Find a session or create it: atMostOne is None only when nothing
        // matched, and raises when several do.
        let deploy =
            server
            |> Server.sessions
            |> Query.where (SessionFields.name |> Filter.eq "deploy")

        let! existing = deploy |> Query.atMostOne token

        if existing.IsNone then
            let! _ =
                owned.Value
                |> Server.newSession token (SessionSpec.running "deploy" "exec sleep 60")

            ()

        let! found = deploy |> Query.atMostOne token

        let! several =
            task {
                try
                    let! _ = server |> Server.sessions |> Query.atMostOne token
                    return "one or none"
                with :? InvalidOperationException ->
                    return "refused"
            }

        printfn "logged: %b" logged.Found

        match named with
        | Ok session -> printfn "named: Ok \"%s\"" session.Name
        | Error NoMatches -> printfn "named: Error NoMatches"
        | Error MultipleMatches -> printfn "named: Error MultipleMatches"

        let formatNames (items: seq<string>) =
            "[" + (items |> Seq.map (fun s -> $"\"{s}\"") |> String.concat "; ") + "]"

        let formatIntOption (value: int option) =
            match value with
            | Some n -> $"Some {n}"
            | None -> "None"

        printfn "tailing: %s" (formatNames (tailing |> Seq.map _.Name))
        printfn "make panes: %s" (formatIntOption makePanes)
        printfn "error row: %s" (formatIntOption errorRow)
        printfn "active panes: %d" active.Count
        printfn "deploy: absent %b, then found %b" existing.IsNone found.IsSome
        printfn "at most one of every session: %s" several

    }

runAsync().GetAwaiter().GetResult()
```
<!-- endfsharp-snippet -->

It prints:

<!-- fsharp-output: Queries -->
```text
logged: true
named: Ok "build"
tailing: ["logs"]
make panes: Some 1
error row: Some 1
active panes: 2
deploy: absent true, then found true
at most one of every session: refused
```
<!-- endfsharp-output -->

`Query.showing` and `Pane.findOnScreen` search only the rows on screen, as
`find-window -C` does. To search history, capture the pane with
`Pane.capture` and filter the lines. tmux evaluates case-sensitive string,
flag, identifier and count conditions; case-insensitive and regex conditions
are applied only by the recheck.

## List sessions, windows, panes, and clients

This program creates two detached sessions, each with one window and pane.
The four reads report those objects and an empty client list. A listing
captures scalar fields; it does not populate child relations.

```console
$ dotnet run \
    --project examples/LibTmux.FSharp.Examples/LibTmux.FSharp.Examples.fsproj \
    --configuration Release \
    --framework net10.0 \
    -p:ExampleProgram=ServerListings
```

<!-- fsharp-snippet: ServerListings -->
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

        use! _demo =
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
        let! windows = server |> Server.windows |> Query.list token
        let! panes = server |> Server.panes |> Query.list token
        let! clients = server |> Server.clients |> Query.list token

        for session in sessions do
            printfn "Session: %s (%O)" session.Name session.Id

        printfn "Windows: %d; panes: %d; clients: %d" windows.Count panes.Count clients.Count

    }

runAsync().GetAwaiter().GetResult()
```
<!-- endfsharp-snippet -->

It prints:

<!-- fsharp-output: ServerListings -->
```text
Session: demo ($0)
Session: worker ($1)
Windows: 2; panes: 2; clients: 0
```
<!-- endfsharp-output -->

The two sessions each hold one window and one pane, and no client is attached.
Window listings preserve placements: a window linked into several sessions
can appear several times.

## Look up an object and handle absence

Session, window, and pane lookups take typed IDs. Client lookup takes an
exact, case-sensitive name. The program attaches a control client so it can
exercise successful client lookup without an interactive terminal.

```console
$ dotnet run \
    --project examples/LibTmux.FSharp.Examples/LibTmux.FSharp.Examples.fsproj \
    --configuration Release \
    --framework net10.0 \
    -p:ExampleProgram=ServerLookups
```

<!-- fsharp-snippet: ServerLookups -->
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

        let server = owned.Value
        let! windows = server |> Server.windows |> Query.list token
        let! panes = server |> Server.panes |> Query.list token
        let window = windows |> Seq.exactlyOne
        let pane = panes |> Seq.exactlyOne

        use! _control = server |> Control.enter token
        let! clients = server |> Server.clients |> Query.list token
        let client = clients |> Seq.exactlyOne

        let! foundSession = server |> Server.tryFindSession token demo.Value.Id
        let! foundWindow = server |> Server.tryFindWindow token window.Id
        let! foundPane = server |> Server.tryFindPane token pane.Id
        let! foundClient = server |> Server.tryFindClient token client.Name

        let! missingSession =
            server |> Server.tryFindSession token (SessionId Int32.MaxValue)

        let! missingWindow = server |> Server.tryFindWindow token (WindowId Int32.MaxValue)
        let! missingPane = server |> Server.tryFindPane token (PaneId Int32.MaxValue)
        let! missingClient = server |> Server.tryFindClient token (client.Name + "-missing")

        let formatStringOption (value: string option) =
            match value with
            | Some text -> $"Some \"{text}\""
            | None -> "None"

        let formatBoolOption (value: bool option) =
            match value with
            | Some flag ->
                let text = if flag then "true" else "false"
                $"Some {text}"
            | None -> "None"

        let missingFlags =
            [
                missingSession.IsSome
                missingWindow.IsSome
                missingPane.IsSome
                missingClient.IsSome
            ]
            |> List.map (fun flag -> if flag then "true" else "false")
            |> String.concat "; "

        printfn "session: %s" (formatStringOption (foundSession |> Option.map _.Name))
        printfn "window: %s" (formatStringOption (foundWindow |> Option.map _.Name))
        printfn "pane: %s" (formatBoolOption (foundPane |> Option.map (fun found -> found.Id = pane.Id)))
        printfn "client: %s" (formatBoolOption (foundClient |> Option.map (fun found -> found.Name = client.Name)))
        printfn "missing: [%s]" missingFlags
    }

runAsync().GetAwaiter().GetResult()
```
<!-- endfsharp-snippet -->

It prints:

<!-- fsharp-output: ServerLookups -->
```text
session: Some "demo"
window: Some "shell"
pane: Some true
client: Some true
missing: [false; false; false; false]
```
<!-- endfsharp-output -->

Each lookup finds the object it was given, and each lookup of an ID or name
that does not exist returns `None`. `None` means a successful read found no
matching object. Connection failures, command failures, stale server
generations, and cancellation propagate as errors.
