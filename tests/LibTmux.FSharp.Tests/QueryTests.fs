namespace LibTmux.FSharp.Tests

open System
open System.Collections.Generic
open System.Linq
open System.Linq.Expressions
open System.Threading
open System.Threading.Tasks
open Microsoft.FSharp.Linq.RuntimeHelpers
open LibTmux
open LibTmux.Internal
open LibTmux.Query
open LibTmux.FSharp
open Xunit

module QueryTests =
    let private translate (quotation: Quotations.Expr<Func<'T, bool>>) =
        quotation
        |> LeafExpressionConverter.QuotationToExpression
        |> fun expression -> QueryExtensions.Translate(expression :?> Expression<Func<'T, bool>>)

    [<Fact>]
    let ``named filters preserve core documents and relation depth`` () =
        let expected =
            translate
                <@
                    Func<LibTmux.Session, bool>(fun session ->
                        session.Name.StartsWith("dev-", StringComparison.Ordinal)
                        && session.Attached
                        && session.Windows.Any(fun window ->
                            window.Panes.Any(fun pane -> pane.CurrentCommand = "nvim" || pane.CurrentCommand = "vim")))
                @>

        let editors =
            Filter.oneOf [ "nvim"; "vim" ] PaneFields.currentCommand
            |> Filter.any WindowFields.panes
            |> Filter.any SessionFields.windows

        let actual =
            Filter.allOf
                [
                    Filter.startsWith "dev-" SessionFields.name
                    Filter.eq true SessionFields.attached
                    editors
                ]
            |> Filter.toDocument

        Assert.Equal(expected, actual)
        Assert.Equal(SnapshotDepth.Panes, actual.RequiredSnapshotDepth)

    [<Fact>]
    let ``all and none preserve core quantifiers and disjunction preserves operand order`` () =
        let id = PaneId 17
        let pane = Filter.eq id PaneFields.id

        let all =
            translate <@ Func<LibTmux.Window, bool>(fun window -> window.Panes.All(fun child -> child.Id = id)) @>

        let none =
            translate <@ Func<LibTmux.Window, bool>(fun window -> not (window.Panes.Any(fun child -> child.Id = id))) @>

        Assert.Equal(all, pane |> Filter.all WindowFields.panes |> Filter.toDocument)
        Assert.Equal(none, pane |> Filter.none WindowFields.panes |> Filter.toDocument)
        let other = Filter.eq (PaneId 18) PaneFields.id

        Assert.NotEqual(
            Filter.anyOf [ pane; other ] |> Filter.toDocument,
            Filter.anyOf [ other; pane ] |> Filter.toDocument
        )

    [<Fact>]
    let ``construction retains core structural limits`` () =
        let pane = Filter.eq (PaneId 17) PaneFields.id

        Assert.Throws<UnsupportedQueryExpressionException>(fun () -> Filter.allOf (List.replicate 180 pane) |> ignore)
        |> ignore

        Assert.Throws<UnsupportedQueryExpressionException>(fun () ->
            [ 1..40 ] |> List.fold (fun filter _ -> Filter.negate filter) pane |> ignore)
        |> ignore

    [<Fact>]
    let ``empty combinators are identities and singleton keeps its document`` () =
        let generation = ServerGeneration(93, 903)

        let connection =
            TmuxConnection(
                ServerConnectionOptions(SocketName = "fsharp-empty-combinators"),
                Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun _ _ ->
                    raise (InvalidOperationException "A filter reached tmux."))
            )

        let pane =
            Pane(Server(connection, generation, "tmux 3.7"), connection, generation, PaneId 17, Dictionary())

        let matches filter = Filter.toPredicate filter pane

        Assert.True(matches (Filter.allOf<LibTmux.Pane> []))
        Assert.False(matches (Filter.anyOf<LibTmux.Pane> []))
        Assert.False(matches (Filter.oneOf [] PaneFields.id))
        Assert.True(matches (Filter.notOneOf [] PaneFields.id))
        Assert.True(matches (Filter.oneOf [ PaneId 3; PaneId 17 ] PaneFields.id))
        let filter = Filter.eq (PaneId 17) PaneFields.id
        Assert.Same(Filter.toDocument filter, Filter.toDocument (Filter.allOf [ filter ]))
        Assert.Same(Filter.toDocument filter, Filter.toDocument (Filter.anyOf [ filter ]))

    type private CountRow = { SessionWindows: int64 }

    [<Fact>]
    let ``lookups preserve the core documents C# translation produces`` () =
        Assert.Equal(
            translate
                <@
                    Func<LibTmux.Session, bool>(fun session ->
                        session.Name.Contains("dev", StringComparison.OrdinalIgnoreCase))
                @>,
            Filter.containsIgnoreCase "dev" SessionFields.name |> Filter.toDocument
        )

        Assert.Equal(
            translate
                <@
                    Func<LibTmux.Session, bool>(fun session ->
                        session.Name.EndsWith("-ci", StringComparison.OrdinalIgnoreCase))
                @>,
            Filter.endsWithIgnoreCase "-ci" SessionFields.name |> Filter.toDocument
        )

        Assert.Equal(
            translate <@ Func<LibTmux.Session, bool>(fun session -> session.Name <> "dev") @>,
            Filter.ne "dev" SessionFields.name |> Filter.toDocument
        )

        let ignoreCase =
            Text.RegularExpressions.RegexOptions.IgnoreCase
            ||| Text.RegularExpressions.RegexOptions.CultureInvariant

        Assert.Equal(
            translate
                <@
                    Func<LibTmux.Session, bool>(fun session ->
                        Text.RegularExpressions.Regex.IsMatch(session.Name, "^dev", ignoreCase))
                @>,
            Filter.matchesIgnoreCase "^dev" SessionFields.name |> Filter.toDocument
        )

        let id = SessionId 3

        Assert.Equal(
            translate <@ Func<LibTmux.Session, bool>(fun session -> session.Id <> id) @>,
            Filter.ne id SessionFields.id |> Filter.toDocument
        )

        Assert.Equal(
            translate <@ Func<CountRow, bool>(fun row -> row.SessionWindows > 2L) @>,
            Filter.gt 2 SessionFields.windowCount |> Filter.toDocument
        )

    [<Fact>]
    let ``native predicate compilation is cached per filter`` () =
        let filter = Filter.eq (PaneId 17) PaneFields.id

        Assert.Same(Filter.toPredicate filter, Filter.toPredicate filter)

    [<Fact>]
    let ``null filters preserve captured unavailable values and reject uncaptured fields`` () =
        let generation = ServerGeneration(93, 903)

        let connection =
            TmuxConnection(
                ServerConnectionOptions(SocketName = "fsharp-null-filter-unit"),
                Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun _ _ ->
                    raise (InvalidOperationException "A captured field reached tmux."))
            )

        let server = Server(connection, generation, "tmux 3.7")

        let missing =
            Pane(server, connection, generation, PaneId 0, Dictionary<string, string>())

        let unavailableFields = Dictionary<string, string>()
        unavailableFields.Add("pane_current_command", Unchecked.defaultof<string>)

        let unavailable = Pane(server, connection, generation, PaneId 0, unavailableFields)
        let emptyFields = Dictionary<string, string>()
        emptyFields.Add("pane_current_command", String.Empty)

        let empty = Pane(server, connection, generation, PaneId 0, emptyFields)
        let isNull = Filter.isNull PaneFields.currentCommand |> Filter.toPredicate

        Assert.Throws<IncompleteSnapshotException>(fun () -> isNull missing |> ignore)
        |> ignore

        Assert.True(isNull unavailable)
        Assert.False(isNull empty)

    [<Fact>]
    let ``nullable and typed ID constants use core semantics`` () =
        let expected =
            translate <@ Func<LibTmux.Pane, bool>(fun pane -> pane.CurrentCommand = null) @>

        Assert.Equal(expected, Filter.isNull PaneFields.currentCommand |> Filter.toDocument)
        let id = PaneId 17
        let expectedId = translate <@ Func<LibTmux.Pane, bool>(fun pane -> pane.Id = id) @>
        Assert.Equal(expectedId, Filter.eq id PaneFields.id |> Filter.toDocument)

    [<Fact>]
    let ``Window.panes preserves linked window placement index`` () =
        task {
            let ct = TestContext.Current.CancellationToken

            use! scope =
                LibTmux.Testing.TmuxTestFactory().CreateSessionAsync(cancellationToken = ct)

            let! windows = scope.Session.GetWindowsAsync(ct)
            let original = windows[0]
            let firstIndex = original.Index
            let secondIndex = if firstIndex = 7 then 8 else 7

            do!
                original.LinkAsync(
                    LinkWindowRequest(scope.Session.Id.ToString(), TargetIndex = string secondIndex, Detach = true),
                    ct
                )

            let! listed = scope.Session.GetWindowsAsync(ct)

            let atFirst =
                listed |> Seq.find (fun w -> w.Id = original.Id && w.Index = firstIndex)

            let atSecond =
                listed |> Seq.find (fun w -> w.Id = original.Id && w.Index = secondIndex)

            let! panesFirst = atFirst |> Window.panes |> Query.list ct
            let! panesSecond = atSecond |> Window.panes |> Query.list ct

            Assert.Equal(firstIndex, Assert.Single(panesFirst).Window.Index)
            Assert.Equal(secondIndex, Assert.Single(panesSecond).Window.Index)
        }

    [<Fact>]
    let ``isNone and isSome filter optional pane_dead_status accurately`` () =
        let generation = ServerGeneration(93, 903)

        let connection =
            TmuxConnection(
                ServerConnectionOptions(SocketName = "fsharp-option-filter-unit"),
                Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun _ _ ->
                    raise (InvalidOperationException "A captured field reached tmux."))
            )

        let server = Server(connection, generation, "tmux 3.7")

        let runningFields = Dictionary<string, string>()
        runningFields.Add("pane_dead_status", "")
        let running = Pane(server, connection, generation, PaneId 1, runningFields)

        let exitedFields = Dictionary<string, string>()
        exitedFields.Add("pane_dead_status", "3")
        let exited = Pane(server, connection, generation, PaneId 2, exitedFields)

        let isNoneDoc = Filter.isNone PaneFields.deadStatus |> Filter.toDocument
        let isSomeDoc = Filter.isSome PaneFields.deadStatus |> Filter.toDocument
        Assert.Equal(Filter.eq None PaneFields.deadStatus |> Filter.toDocument, isNoneDoc)
        Assert.Equal(Filter.ne None PaneFields.deadStatus |> Filter.toDocument, isSomeDoc)

        let isNonePred = Filter.isNone PaneFields.deadStatus |> Filter.toPredicate
        let isSomePred = Filter.isSome PaneFields.deadStatus |> Filter.toPredicate
        Assert.True(isNonePred running)
        Assert.False(isNonePred exited)
        Assert.False(isSomePred running)
        Assert.True(isSomePred exited)

        // Verify string null equality/inequality retains NullConstant semantics without boxing.
        let nullTitle = Unchecked.defaultof<string>
        let eqNullDoc = Filter.eq nullTitle PaneFields.title |> Filter.toDocument
        let neNullDoc = Filter.ne nullTitle PaneFields.title |> Filter.toDocument
        let isNullDoc = Filter.isNull PaneFields.title |> Filter.toDocument
        Assert.Equal(isNullDoc, eqNullDoc)
        Assert.NotEqual(isNullDoc, neNullDoc)

        let titleNullFields = Dictionary<string, string>()
        titleNullFields.Add("pane_title", nullTitle)
        let titleNullPane = Pane(server, connection, generation, PaneId 3, titleNullFields)
        Assert.True((Filter.toPredicate (Filter.eq nullTitle PaneFields.title)) titleNullPane)
        Assert.False((Filter.toPredicate (Filter.ne nullTitle PaneFields.title)) titleNullPane)

    [<Fact>]
    let ``Query.where and whereUnsafe reject null filter`` () =
        let connection =
            TmuxConnection(
                ServerConnectionOptions(SocketName = "fsharp-where-null-unit"),
                Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun _ _ ->
                    raise (InvalidOperationException "Null filter validation must not reach tmux."))
            )

        let server = Server(connection, ServerGeneration(94, 904), "tmux 3.7")
        let query = server |> Server.panes

        let whereEx =
            Assert.Throws<ArgumentNullException>(fun () ->
                query |> Query.where (Unchecked.defaultof<Filter<LibTmux.Pane>>) |> ignore)

        Assert.Equal("filter", whereEx.ParamName)

        let unsafeEx =
            Assert.Throws<ArgumentNullException>(fun () ->
                query |> Query.whereUnsafe (Unchecked.defaultof<UnsafeTmuxFilter>) |> ignore)

        Assert.Equal("filter", unsafeEx.ParamName)
