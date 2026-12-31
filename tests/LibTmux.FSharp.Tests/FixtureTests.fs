namespace LibTmux.FSharp.Tests

// fsharp-snippet: XunitClassFixture
open System
open System.Threading.Tasks
open LibTmux
open LibTmux.FSharp
open LibTmux.Testing
open Xunit

/// Starts one private tmux server for a test class, and stops it after the class's last test.
type TmuxFixture() =
    let mutable scope: TemporaryHierarchyScope option = None

    member _.Pane =
        match scope with
        | Some started -> started.Pane
        | None -> invalidOp "The tmux fixture has not started."

    interface IAsyncLifetime with
        member _.InitializeAsync() =
            ValueTask(
                task {
                    let! started =
                        TmuxTestFactory()
                            .CreateHierarchyAsync(cancellationToken = TestContext.Current.CancellationToken)

                    scope <- Some started
                }
            )

    interface IAsyncDisposable with
        member _.DisposeAsync() =
            match scope with
            | Some started -> started.DisposeAsync()
            | None -> ValueTask.CompletedTask

// Each test splits a shell of its own from the fixture's pane, so tests
// that run in any order do not read each other's output.
type ShellTests(fixture: TmuxFixture) =
    interface IClassFixture<TmuxFixture>

    [<Fact>]
    member _.``a command run in its own shell returns what it printed``() =
        task {
            let cancellationToken = TestContext.Current.CancellationToken

            Assert.SkipWhen(
                not (fixture.Pane.Server.Version.Value.IsAtLeast(TmuxVersion.Parse "3.4")),
                "Running a command in a pane needs tmux 3.4."
            )

            let! shell =
                fixture.Pane
                |> Pane.split cancellationToken (SplitPaneRequest(Command = "/bin/sh"))

            let! result =
                shell
                |> Pane.run cancellationToken (TimeSpan.FromSeconds 10.) "printf 'hello\\n'"

            Assert.Equal<string list>([ "hello" ], List.ofSeq result.Output)
        }
// endfsharp-snippet

// A program gets a session of its own on the fixture's server, so these
// leave the fixture's pane and session as they found them.
type ProgramTests(fixture: TmuxFixture) =
    let supported () =
        fixture.Pane.Server.Version.Value.IsAtLeast(TmuxVersion.Parse "3.6")

    let requireProgram () =
        Assert.SkipWhen(not (supported ()), "An owned program needs tmux 3.6.")

    let sessions cancellationToken =
        task {
            let! listed = fixture.Pane.Server |> Server.sessions |> Query.list cancellationToken
            return listed |> Seq.map (fun session -> session.Id) |> List.ofSeq
        }

    interface IClassFixture<TmuxFixture>

    [<Fact>]
    member _.``a program run to its exit reports its status and leaves no session``() =
        task {
            let cancellationToken = TestContext.Current.CancellationToken
            requireProgram ()
            let! before = sessions cancellationToken

            let! result =
                fixture.Pane.Server
                |> OwnedProgram.run
                    cancellationToken
                    (TimeSpan.FromSeconds 60.)
                    (ProgramOptions("/bin/sh", [ "-c"; "exit 7" ]))

            let! after = sessions cancellationToken

            match result with
            | ProgramRun.Exited status -> Assert.Equal(7, status)
            | ProgramRun.Signaled signal -> Assert.Fail("The program was ended by " + signal + ".")

            Assert.Equal<SessionId list>(before, after)
        }

    [<Fact>]
    member _.``a spawned program is ended on request and its session goes with its owner``() =
        task {
            let cancellationToken = TestContext.Current.CancellationToken
            requireProgram ()
            let! before = sessions cancellationToken

            let! result =
                task {
                    use! program =
                        fixture.Pane.Server
                        |> OwnedProgram.spawn cancellationToken (ProgramOptions("sleep", [ "600" ]))

                    do! program.TerminateAsync cancellationToken
                    return! program |> OwnedProgram.wait cancellationToken (TimeSpan.FromSeconds 60.)
                }

            let! after = sessions cancellationToken

            match result with
            | ProgramRun.Signaled signal -> Assert.Equal("TERM", signal)
            | ProgramRun.Exited status -> Assert.Fail("The program exited with " + string status + ".")

            Assert.Equal<SessionId list>(before, after)
        }

    [<Fact>]
    member _.``work that fails still has its program removed``() =
        task {
            let cancellationToken = TestContext.Current.CancellationToken
            requireProgram ()
            let! before = sessions cancellationToken

            let! failure =
                Assert.ThrowsAsync<InvalidOperationException>(fun () ->
                    fixture.Pane.Server
                    |> OwnedProgram.withProgram cancellationToken (ProgramOptions("sleep", [ "600" ])) (fun _ _ ->
                        Task.FromException<int>(InvalidOperationException "the work failed"))
                    :> Task)

            let! after = sessions cancellationToken
            Assert.Equal("the work failed", failure.Message)
            Assert.Equal<SessionId list>(before, after)
        }

    [<Fact>]
    member _.``a program is refused below tmux 3.6 and leaves no session``() =
        task {
            let cancellationToken = TestContext.Current.CancellationToken
            Assert.SkipWhen(supported (), "An owned program is promised here.")
            let! before = sessions cancellationToken

            let! refusal =
                Assert.ThrowsAsync<TmuxVersionTooLowException>(fun () ->
                    fixture.Pane.Server
                    |> OwnedProgram.run
                        cancellationToken
                        (TimeSpan.FromSeconds 60.)
                        (ProgramOptions("/bin/sh", [ "-c"; "exit 7" ]))
                    :> Task)

            let! after = sessions cancellationToken
            Assert.Equal("program-owned", refusal.CapabilityId)
            Assert.Equal<SessionId list>(before, after)
        }
