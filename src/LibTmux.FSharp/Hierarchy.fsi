namespace LibTmux.FSharp

open System
open System.Collections.Generic
open System.Threading
open System.Threading.Tasks
open LibTmux

/// <summary>Starts server reads and queries with the caller's cancellation token.</summary>
/// <remarks>
/// <para>
/// Each function takes the value it acts on last. One that runs a tmux command
/// also takes the cancellation token first and returns a <c>Task</c>, so a
/// call reads <c>Server.tryFindSession token id server</c> or
/// <c>server |> Server.tryFindSession token id</c>, and
/// <see cref="M:LibTmux.FSharp.TmuxAsync.awaitTask" /> turns the task into an
/// <c>Async</c>. The server is the core <c>LibTmux.Server</c> handle, which is
/// immutable and safe to share.
/// </para>
/// <para>
/// <b>What is on here</b>
/// </para>
/// <para>
/// A tmux server does a great many things, but this module covers the part an
/// F# caller reaches first. The rest lives in the sibling modules and on the
/// core handle. The members fall into a few groups:
/// </para>
/// <para>
/// <b>Connecting.</b> Find a server already listening on the socket the options
/// name, which never starts one, or start one there and own it, which stops it
/// when the scope is disposed and refuses a server already listening on the
/// default socket. Bounding the server by a timeout makes a command that
/// outlasts it fail as <c>MayHaveRun</c>. Entering control mode opens a control
/// client that reports what tmux does.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Server.connect" />,
/// <see cref="M:LibTmux.FSharp.Server.createOwned" />,
/// <see cref="M:LibTmux.FSharp.Server.within" />,
/// <see cref="M:LibTmux.FSharp.Control.enter" />
/// </para>
/// <para>
/// <b>Finding one thing.</b> Look one up by id, or a client by its exact name;
/// a client name that is null, empty or whitespace throws
/// <see cref="T:System.ArgumentException" />. Each returns <c>None</c> after a
/// successful lookup establishes absence, and connection, command and
/// cancellation errors propagate unchanged.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Server.tryFindSession" />,
/// <see cref="M:LibTmux.FSharp.Server.tryFindSessionByName" />,
/// <see cref="M:LibTmux.FSharp.Server.tryFindWindow" />,
/// <see cref="M:LibTmux.FSharp.Server.tryFindPane" />,
/// <see cref="M:LibTmux.FSharp.Server.tryFindClient" />
/// </para>
/// <para>
/// <b>Listing everything.</b> Describe a listing of sessions, windows, panes, or
/// clients as a <see cref="T:LibTmux.FSharp.Query`1" />, which reads nothing
/// until it is run; every run reads tmux again. A linked window appears once
/// for each session it is linked into, and tmux narrows a filtered client
/// listing only from tmux 3.4, so older tmux lists every client. Capturing
/// reads the tree to the depth asked for and returns a new handle whose
/// captured relations answer without another command.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Server.sessions" />,
/// <see cref="M:LibTmux.FSharp.Server.windows" />,
/// <see cref="M:LibTmux.FSharp.Server.panes" />,
/// <see cref="M:LibTmux.FSharp.Server.clients" />,
/// <see cref="M:LibTmux.FSharp.Server.capture" />,
/// <see cref="M:LibTmux.FSharp.Snapshot.relation" />
/// </para>
/// <para>
/// <b>Querying things and getting around.</b> Narrow a listing with the
/// <see cref="T:LibTmux.FSharp.Query" /> module and a
/// <see cref="T:LibTmux.FSharp.Filter`1" /> built from
/// <see cref="T:LibTmux.FSharp.SessionFields" />,
/// <see cref="T:LibTmux.FSharp.WindowFields" />,
/// <see cref="T:LibTmux.FSharp.PaneFields" />, or
/// <see cref="T:LibTmux.FSharp.ClientFields" />; a raw filter handed to tmux
/// keeps no rows, rather than failing, when it is malformed, and a raw client
/// filter throws <see cref="T:LibTmux.TmuxVersionTooLowException" /> on tmux
/// older than 3.4. Running the query lists its matches; to read a single
/// one, <c>exactlyOne</c> says why there is not exactly one, <c>tryExactlyOne</c>
/// answers <c>None</c> for none or several, and <c>atMostOne</c> answers
/// <c>None</c> only for none and throws for several. Moving between levels
/// starts a query inside a session or window, and the active pane is read from
/// tmux.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Query.where" />,
/// <see cref="M:LibTmux.FSharp.Query.whereUnsafe" />,
/// <see cref="M:LibTmux.FSharp.Query.showing" />,
/// <see cref="M:LibTmux.FSharp.Query.list" />,
/// <see cref="M:LibTmux.FSharp.Query.exactlyOne" />,
/// <see cref="M:LibTmux.FSharp.Query.tryExactlyOne" />,
/// <see cref="M:LibTmux.FSharp.Query.atMostOne" />,
/// <see cref="M:LibTmux.FSharp.Query.matching" />,
/// <see cref="M:LibTmux.FSharp.Selection.exactlyOne" />,
/// <see cref="M:LibTmux.FSharp.Session.windows" />,
/// <see cref="M:LibTmux.FSharp.Session.panes" />,
/// <see cref="M:LibTmux.FSharp.Window.panes" />,
/// <see cref="M:LibTmux.FSharp.Session.activePane" />,
/// <see cref="M:LibTmux.FSharp.Window.activePane" />
/// </para>
/// <para>
/// <b>Changing things.</b> Creating a session from a
/// <see cref="T:LibTmux.FSharp.SessionSpec" /> includes its windows and their
/// splits, made one step after another, so a failure part way leaves what was
/// already created. A name already taken throws
/// <see cref="T:LibTmux.TmuxSessionExistsException" />. Everything after that is
/// a function on the value it changes, in the Session, Window, and Pane modules,
/// and the Chain module runs several commands in one tmux invocation.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Server.newSession" />,
/// <see cref="M:LibTmux.FSharp.Server.newOwnedSession" />,
/// <see cref="T:LibTmux.FSharp.Session" />,
/// <see cref="T:LibTmux.FSharp.Window" />,
/// <see cref="T:LibTmux.FSharp.Pane" />,
/// <see cref="T:LibTmux.FSharp.Chain" />
/// </para>
/// <para>
/// <b>Options and hooks.</b> This module has none.
/// <see cref="T:LibTmux.FSharp.Options" /> reads and writes an option through a
/// typed key, given the options of the scope the option belongs to, such as the
/// core handle's <c>Options</c> for a server option. Its global hooks are the
/// handle's <c>Hooks</c>.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Options.get" />,
/// <see cref="M:LibTmux.FSharp.Options.set" />
/// </para>
/// <para>
/// Paste buffers, key bindings, configuration, shell commands, wait-for
/// channels, and the message log are members of the core <c>LibTmux.Server</c>,
/// which F# calls like any .NET type, and so are menus, command prompts,
/// confirmations, and the commands that attach, switch, detach, lock, or suspend
/// a client. All but attach act on an attached client, and tmux refuses them
/// when there is none; attaching makes the client instead, so it needs a
/// terminal of its own. Anything tmux can do that is not here is reachable
/// through the core handle's <c>ExecuteCommandAsync</c>, which runs one raw
/// command and hands back its result, or through
/// <see cref="T:LibTmux.FSharp.Chain" />, which runs several in one tmux
/// invocation.
/// </para>
/// </remarks>
[<RequireQualifiedAccess>]
module Server =
    /// <summary>Starts a server on the socket the options name and owns it; disposing the scope stops it.</summary>
    /// <remarks>
    /// The core's <c>Server.CreateOwnedAsync</c>, named so F# need not qualify
    /// the type this module shares a name with. A server already listening on
    /// the default socket is refused rather than owned.
    /// </remarks>
    /// <exception cref="T:System.InvalidOperationException">A server is already listening on the default socket.</exception>
    /// <exception cref="T:LibTmux.TmuxCommandException">tmux failed to say whether a server is listening, such as on a socket it may not open.</exception>
    val createOwned: cancellationToken: CancellationToken -> options: ServerConnectionOptions -> Task<OwnedServerScope>

    /// <summary>Attaches to a server already listening on the socket the options name.</summary>
    /// <remarks>The core's <c>Server.ConnectAsync</c>; it never starts a server.</remarks>
    val connect: cancellationToken: CancellationToken -> options: ServerConnectionOptions -> Task<LibTmux.Server>

    /// <summary>Queries every session.</summary>
    /// <remarks>Child windows and panes require an explicit capture at the corresponding depth.</remarks>
    val sessions: server: LibTmux.Server -> Query<LibTmux.Session>

    /// <summary>Queries window placements across all sessions.</summary>
    /// <remarks>A linked window appears once for each session it is linked into.</remarks>
    val windows: server: LibTmux.Server -> Query<LibTmux.Window>

    /// <summary>Queries every pane.</summary>
    val panes: server: LibTmux.Server -> Query<LibTmux.Pane>

    /// <summary>Queries attached clients.</summary>
    /// <remarks>tmux narrows a filtered client listing only from tmux 3.4; older tmux lists every client.</remarks>
    val clients: server: LibTmux.Server -> Query<LibTmux.Client>

    /// <summary>Returns the server with every command bounded by a timeout, for it and every handle taken from it.</summary>
    /// <remarks>
    /// The handle shares the connection, so nothing starts or is verified again.
    /// A command that outlasts the bound fails as <c>MayHaveRun</c>; a caller's
    /// own cancellation still reads as cancellation.
    /// </remarks>
    /// <exception cref="T:System.ArgumentOutOfRangeException">The timeout does not run forward.</exception>
    val within: timeout: TimeSpan -> server: LibTmux.Server -> LibTmux.Server

    /// <summary>Creates a session as described: its windows, and each window's splits.</summary>
    /// <remarks>
    /// <para>
    /// tmux gives a new session one window, so the first <c>WindowSpec</c> is
    /// that window: its name, command and directory go into the command that
    /// creates the session. tmux sets environment there for the whole session,
    /// so the first window's must be empty; put it in the session's. Each
    /// later spec creates a window of its own. A window's splits are made in
    /// order, each beside the pane before it.
    /// </para>
    /// <para>
    /// Steps run one after another; a failure part way leaves what was already
    /// created, so kill the session by name to clean up.
    /// </para>
    /// </remarks>
    /// <returns>The session, read again after its windows and panes exist.</returns>
    /// <exception cref="T:System.ArgumentException">
    /// The session and its first window name different directories, the
    /// first window sets an environment, or a split's size is out of range.
    /// </exception>
    /// <exception cref="T:LibTmux.TmuxSessionExistsException">The name is already taken.</exception>
    val newSession:
        cancellationToken: CancellationToken -> spec: SessionSpec -> server: LibTmux.Server -> Task<LibTmux.Session>

    /// <summary>Creates an owned session as described and kills it when the scope is disposed.</summary>
    /// <remarks>
    /// Validates the spec before starting the session. If creating later windows
    /// or splits fails, the scope is disposed before rethrowing, and any cleanup
    /// failure is attached under <c>Control.cleanupFailure</c>.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The session and its first window name different directories, the
    /// first window sets an environment, or a split's size is out of range.
    /// </exception>
    /// <exception cref="T:LibTmux.TmuxSessionExistsException">The name is already taken.</exception>
    val newOwnedSession:
        cancellationToken: CancellationToken -> spec: SessionSpec -> server: LibTmux.Server -> Task<OwnedSessionScope>

    /// <summary>Returns a new server handle captured to the requested depth.</summary>
    /// <remarks>Acquisition is not atomic; retained handles do not refresh themselves.</remarks>
    val capture:
        cancellationToken: CancellationToken -> depth: SnapshotDepth -> server: LibTmux.Server -> Task<LibTmux.Server>

    /// <summary>Returns a session or None after a successful lookup establishes absence.</summary>
    /// <remarks>Connection, command and cancellation errors propagate unchanged.</remarks>
    val tryFindSession:
        cancellationToken: CancellationToken -> id: SessionId -> server: LibTmux.Server -> Task<LibTmux.Session option>

    /// <summary>Returns the session with an exact name or None after a successful lookup establishes absence.</summary>
    /// <remarks>Matches with ordinal equality rather than tmux's prefix matching.</remarks>
    /// <exception cref="T:System.ArgumentException">The name is blank or contains a control character, <c>:</c>, or <c>.</c>.</exception>
    val tryFindSessionByName:
        cancellationToken: CancellationToken -> name: string -> server: LibTmux.Server -> Task<LibTmux.Session option>

    /// <summary>Returns a window or None after a successful lookup establishes absence.</summary>
    /// <remarks>Connection, command and cancellation errors propagate unchanged.</remarks>
    val tryFindWindow:
        cancellationToken: CancellationToken -> id: WindowId -> server: LibTmux.Server -> Task<LibTmux.Window option>

    /// <summary>Returns a pane or None after a successful lookup establishes absence.</summary>
    /// <remarks>Connection, command and cancellation errors propagate unchanged.</remarks>
    val tryFindPane:
        cancellationToken: CancellationToken -> id: PaneId -> server: LibTmux.Server -> Task<LibTmux.Pane option>

    /// <summary>Returns the client with an exact name or None after a successful listing finds no match.</summary>
    /// <remarks>Connection, command and cancellation errors propagate unchanged.</remarks>
    /// <exception cref="T:System.ArgumentException">The client name is null, empty or whitespace.</exception>
    val tryFindClient:
        cancellationToken: CancellationToken -> name: string -> server: LibTmux.Server -> Task<LibTmux.Client option>

/// <summary>Starts queries confined to one session.</summary>
/// <remarks>
/// <para>
/// Each function takes the session it acts on last. One that runs a tmux command
/// also takes the cancellation token first and returns a <c>Task</c>. The
/// session is the core <c>LibTmux.Session</c> handle, which is immutable and
/// safe to share.
/// </para>
/// <para>
/// <b>What is on here</b>
/// </para>
/// <para>
/// A tmux session has a good many members, but this module covers the part an
/// F# caller reaches first. The rest lives on the core handle. The members fall
/// into a few groups:
/// </para>
/// <para>
/// <b>Looking inside.</b> Start a query over the session's windows or panes;
/// either throws <see cref="T:LibTmux.IncompleteSnapshotException" /> when the
/// session was not read through a server. Or ask tmux now for the pane the
/// session shows, its current window's active pane, which throws
/// <see cref="T:LibTmux.TmuxObjectNotFoundException" /> when tmux reports none.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Session.windows" />,
/// <see cref="M:LibTmux.FSharp.Session.panes" />,
/// <see cref="M:LibTmux.FSharp.Session.activePane" />
/// </para>
/// <para>
/// <b>Changing the session.</b> Renaming returns a handle carrying the new name,
/// and tmux expands the name as a format, so a <c>#</c> in it does not survive
/// verbatim. Killing the session takes its windows and panes with it, and leaves
/// off the core's other kill options. Creating a window returns it as the
/// request describes, and cancellation can leave the window created.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Session.rename" />,
/// <see cref="M:LibTmux.FSharp.Session.kill" />,
/// <see cref="M:LibTmux.FSharp.Session.newWindow" />
/// </para>
/// <para>
/// <b>Waiting.</b> Each wait on the session's panes attaches a control client
/// and lets it go when the wait ends. Holding one across a series of waits saves
/// that attach for each, until the handle is disposed; use it with <c>use!</c>.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Session.holdWaitClient" />
/// </para>
/// <para>
/// The rest of a session is on the core <c>LibTmux.Session</c>, which F# calls
/// like any .NET type: selecting and stopping windows, locking, attaching and
/// detaching clients, and the session's options, hooks, and environment.
/// <see cref="T:LibTmux.FSharp.Options" /> reads and writes an option through the
/// options of that scope.
/// </para>
/// </remarks>
[<RequireQualifiedAccess>]
module Session =
    /// <summary>Queries the window placements in a session.</summary>
    /// <exception cref="T:LibTmux.IncompleteSnapshotException">The session was not read through a server.</exception>
    val windows: session: LibTmux.Session -> Query<LibTmux.Window>

    /// <summary>Queries the panes of every window in a session.</summary>
    /// <exception cref="T:LibTmux.IncompleteSnapshotException">The session was not read through a server.</exception>
    val panes: session: LibTmux.Session -> Query<LibTmux.Pane>

    /// <summary>Reads from tmux the pane the session shows: its current window's active pane.</summary>
    /// <remarks>The core's <c>Session.GetActivePaneAsync</c>; a new session's only pane is this one.</remarks>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux reports no such pane.</exception>
    val activePane: cancellationToken: CancellationToken -> session: LibTmux.Session -> Task<LibTmux.Pane>

    /// <summary>Keeps the control client that waits on the session's panes use attached until the handle is disposed.</summary>
    /// <remarks>
    /// The core's <c>Session.HoldWaitClientAsync</c>. Each wait attaches a client and lets it go when it ends;
    /// holding one across a series of waits saves that attach for each. Use it with <c>use!</c>.
    /// </remarks>
    val holdWaitClient: cancellationToken: CancellationToken -> session: LibTmux.Session -> Task<IAsyncDisposable>

    /// <summary>Renames the session and returns a handle carrying the new name.</summary>
    /// <remarks>tmux expands the name as a format, so a <c>#</c> in it does not survive verbatim.</remarks>
    val rename:
        cancellationToken: CancellationToken -> name: string -> session: LibTmux.Session -> Task<LibTmux.Session>

    /// <summary>Kills the session, with its windows and panes.</summary>
    /// <remarks>The core's <c>Session.KillAsync</c> with its other options left off.</remarks>
    val kill: cancellationToken: CancellationToken -> session: LibTmux.Session -> Task

    /// <summary>Creates a window in the session as the request describes, and returns it.</summary>
    /// <remarks>The core's <c>Session.CreateWindowAsync</c>; cancellation can leave the window created.</remarks>
    val newWindow:
        cancellationToken: CancellationToken ->
        request: NewWindowRequest ->
        session: LibTmux.Session ->
            Task<LibTmux.Window>

    /// <summary>Creates a detached window in the session with the given name.</summary>
    /// <exception cref="T:System.ArgumentException">The name is blank.</exception>
    val newWindowNamed:
        cancellationToken: CancellationToken -> name: string -> session: LibTmux.Session -> Task<LibTmux.Window>

    /// <summary>Creates a window from a <c>WindowSpec</c>, applies its splits in order, and returns the window.</summary>
    /// <remarks>Full-flag creation (<c>Session.newWindow</c>) intentionally accepts the core request record rather than duplicating multi-field DTOs. If a later split fails, the newly created window remains in the session.</remarks>
    /// <exception cref="T:System.ArgumentOutOfRangeException">A split size is out of range.</exception>
    val newWindowWith:
        cancellationToken: CancellationToken -> spec: WindowSpec -> session: LibTmux.Session -> Task<LibTmux.Window>

/// <summary>Identifies window placements and starts queries confined to one window.</summary>
/// <remarks>
/// <para>
/// Each function takes the window it acts on last. One that runs a tmux command
/// also takes the cancellation token first and returns a <c>Task</c>. The
/// window is the core <c>LibTmux.Window</c> handle, which is immutable and safe
/// to share, and a function that changes it returns a handle carrying the state
/// afterwards.
/// </para>
/// <para>
/// <b>What is on here</b>
/// </para>
/// <para>
/// A tmux window has a good many members, but this module covers the part an F#
/// caller reaches first. The rest lives on the core handle. The members fall
/// into a few groups:
/// </para>
/// <para>
/// <b>Looking inside.</b> Start a query over the window's panes, which throws
/// <see cref="T:LibTmux.IncompleteSnapshotException" /> when the window was not
/// read through a server. Or ask tmux now for the window's active pane, which
/// throws <see cref="T:LibTmux.TmuxObjectNotFoundException" /> when tmux reports
/// none. A linked window is one placement per session, and the placement key
/// names the session and index a handle was captured at.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Window.panes" />,
/// <see cref="M:LibTmux.FSharp.Window.activePane" />,
/// <see cref="M:LibTmux.FSharp.Window.placementKey" />
/// </para>
/// <para>
/// <b>Arranging.</b> Layouts are passed as a typed <c>Layout</c> union
/// (<c>EvenHorizontal</c>, <c>Tiled</c>, <c>Custom</c>): a blank custom string
/// raises <see cref="T:System.ArgumentException" />, an unrecognised layout is
/// refused with <see cref="T:LibTmux.TmuxWindowException" /> before anything is
/// sent, and a layout form unavailable on the running tmux release raises
/// <see cref="T:LibTmux.TmuxUnsupportedOnReleaseException" />. Resizing and
/// moving take the core request.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Window.setLayout" />,
/// <see cref="M:LibTmux.FSharp.Window.resize" />,
/// <see cref="M:LibTmux.FSharp.Window.move" />
/// </para>
/// <para>
/// <b>Changing the window.</b> Renaming returns a handle carrying the new name,
/// and tmux expands the name as a format, so a <c>#</c> in it does not survive
/// verbatim. Selecting makes the window its session's current one. Killing the
/// window takes its panes with it, and leaves off the core's other kill options.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Window.rename" />,
/// <see cref="M:LibTmux.FSharp.Window.select" />,
/// <see cref="M:LibTmux.FSharp.Window.kill" />
/// </para>
/// <para>
/// The rest of a window is on the core <c>LibTmux.Window</c>, which F# calls like
/// any .NET type: creating panes, linking and unlinking, rotating, its options
/// and hooks, and the raw command through <c>ExecuteCommandAsync</c>.
/// </para>
/// </remarks>
[<RequireQualifiedAccess>]
module Window =
    /// <summary>Returns a comparable key including the captured session and window index.</summary>
    /// <exception cref="T:LibTmux.IncompleteSnapshotException">The placement was not captured.</exception>
    val placementKey: window: LibTmux.Window -> WindowPlacementKey

    /// <summary>Queries the panes in a window.</summary>
    /// <exception cref="T:LibTmux.IncompleteSnapshotException">The window was not read through a server.</exception>
    val panes: window: LibTmux.Window -> Query<LibTmux.Pane>

    /// <summary>Reads from tmux the window's active pane.</summary>
    /// <remarks>The core's <c>Window.GetActivePaneAsync</c>.</remarks>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux reports no such pane.</exception>
    val activePane: cancellationToken: CancellationToken -> window: LibTmux.Window -> Task<LibTmux.Pane>

    /// <summary>Renames the window and returns a handle carrying the new name.</summary>
    /// <remarks>tmux expands the name as a format, so a <c>#</c> in it does not survive verbatim.</remarks>
    val rename: cancellationToken: CancellationToken -> name: string -> window: LibTmux.Window -> Task<LibTmux.Window>

    /// <summary>Makes the window its session's current window, and returns a handle carrying the state afterwards.</summary>
    val select: cancellationToken: CancellationToken -> window: LibTmux.Window -> Task<LibTmux.Window>

    /// <summary>Kills the window, with its panes.</summary>
    /// <remarks>The core's <c>Window.KillAsync</c> without <c>allExcept</c>.</remarks>
    val kill: cancellationToken: CancellationToken -> window: LibTmux.Window -> Task

    /// <summary>Arranges the window's panes in a typed layout and returns a handle carrying the state afterwards.</summary>
    /// <remarks>The core's <c>Window.SelectLayoutAsync</c> with a typed layout; pass a request to it to cycle layouts instead.</remarks>
    /// <exception cref="T:System.ArgumentException">A custom layout string is blank.</exception>
    /// <exception cref="T:LibTmux.TmuxWindowException">tmux may not recognise the layout, so it is refused before anything is sent.</exception>
    /// <exception cref="T:LibTmux.TmuxUnsupportedOnReleaseException">The layout form requires a newer tmux release.</exception>
    val setLayout:
        cancellationToken: CancellationToken -> layout: Layout -> window: LibTmux.Window -> Task<LibTmux.Window>

    /// <summary>Resizes the window as the request says, and returns a handle carrying the state afterwards.</summary>
    /// <remarks>Full-flag operations (<c>Window.resize</c>, <c>Window.move</c>) accept core request records as escape hatches rather than duplicating multi-field DTOs.</remarks>
    val resize:
        cancellationToken: CancellationToken ->
        request: ResizeWindowRequest ->
        window: LibTmux.Window ->
            Task<LibTmux.Window>

    /// <summary>Resizes the window to explicit width and/or height in cells and returns a refreshed handle.</summary>
    /// <exception cref="T:System.ArgumentOutOfRangeException">A supplied dimension is not positive.</exception>
    val resizeTo:
        cancellationToken: CancellationToken ->
        width: int option ->
        height: int option ->
        window: LibTmux.Window ->
            Task<LibTmux.Window>

    /// <summary>Moves the window as the request says, and returns a handle carrying the state afterwards.</summary>
    val move:
        cancellationToken: CancellationToken ->
        request: MoveWindowRequest ->
        window: LibTmux.Window ->
            Task<LibTmux.Window>

/// <summary>Reads captured pane fields and starts explicit pane operations.</summary>
/// <remarks>
/// <para>
/// Each function takes the pane it acts on last. One that runs a tmux command
/// also takes the cancellation token first and returns a <c>Task</c>. The pane
/// is the core <c>LibTmux.Pane</c> handle, which is immutable and safe to share,
/// and a function that changes it returns a handle carrying the state
/// afterwards.
/// </para>
/// <para>
/// <b>What is on here</b>
/// </para>
/// <para>
/// A tmux pane has a good many members, but this module covers the part an F#
/// caller reaches first. The rest lives on the core handle. The members fall
/// into a few groups:
/// </para>
/// <para>
/// <b>Reading what the pane holds.</b> The working directory and command name
/// are read from the capture and keep an empty string, and throw
/// <see cref="T:LibTmux.IncompleteSnapshotException" /> when the field was not
/// captured. Capturing the contents asks tmux, and reading since a position
/// returns only what the pane printed after it, with <c>LinesMissed</c> when
/// scrollback dropped output first. Finding text on screen searches only the
/// rows tmux shows, counted from 1.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>Captured: <see cref="M:LibTmux.FSharp.Pane.currentPath" />,
/// <see cref="M:LibTmux.FSharp.Pane.currentCommand" /></description>
/// </item>
/// <item>
/// <description>Contents: <see cref="M:LibTmux.FSharp.Pane.capture" />,
/// <see cref="M:LibTmux.FSharp.Pane.readSince" />,
/// <see cref="M:LibTmux.FSharp.Pane.findOnScreen" /></description>
/// </item>
/// </list>
/// <para>
/// <b>Sending input.</b> Text is typed literally, with or without Enter, and a
/// key is pressed with a typed <c>Key</c> value (<c>Enter</c>, <c>Ctrl</c>,
/// <c>Alt</c>, <c>F 1</c>..<c>F 12</c>, <c>Named</c>) validated before dispatch.
/// Cancellation can occur after dispatch and does not undo what was sent.
/// A line whose text was sent but whose Enter failed must not be sent again.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>Text: <see cref="M:LibTmux.FSharp.Pane.sendLine" />,
/// <see cref="M:LibTmux.FSharp.Pane.sendText" /></description>
/// </item>
/// <item>
/// <description>Keys: <see cref="M:LibTmux.FSharp.Pane.pressKey" />,
/// <see cref="M:LibTmux.FSharp.Pane.sendKeys" /></description>
/// </item>
/// </list>
/// <para>
/// <b>Waiting.</b> A wait sleeps on the pane's own output from tmux 3.7 and
/// polls on earlier releases, and returns the outcome <c>TimedOut</c> when time
/// runs out, where only <c>Mirror.waitUntil</c> raises. Text already on screen
/// ends a wait at once.
/// Sending and then waiting counts only output after the keys and discounts the
/// shell's echo of literal text, so it does not match the typed line itself.
/// A wait throws <see cref="T:LibTmux.TmuxPaneException" /> when the pane's
/// program had already exited, and
/// <see cref="T:LibTmux.TmuxObjectNotFoundException" /> when tmux no longer has
/// the pane.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>Wait: <see cref="M:LibTmux.FSharp.Pane.waitForText" />,
/// <see cref="M:LibTmux.FSharp.Pane.waitFor" />,
/// <see cref="M:LibTmux.FSharp.Pane.waitUntil" /></description>
/// </item>
/// <item>
/// <description>Send, then wait: <see cref="M:LibTmux.FSharp.Pane.sendAndWait" />,
/// <see cref="M:LibTmux.FSharp.Pane.sendAndWaitFor" /></description>
/// </item>
/// </list>
/// <para>
/// <b>Running a command.</b> Run a shell command and wait for its exit status
/// and output. The pane must sit at a POSIX shell prompt, a command still
/// running at the timeout keeps running and the result reports
/// <c>TimedOut</c>, and one that was sent but could not be observed fails as
/// <c>MayHaveRun</c>, so inspect the pane before a retry.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Pane.run" />
/// </para>
/// <para>
/// <b>Splitting and arranging.</b> Splitting takes the core request, which
/// carries every split-window option, and cancellation can leave the split
/// applied, so do not retry automatically.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>Split: <see cref="M:LibTmux.FSharp.Pane.split" /></description>
/// </item>
/// <item>
/// <description>Arrange: <see cref="M:LibTmux.FSharp.Pane.resize" />,
/// <see cref="M:LibTmux.FSharp.Pane.swap" />,
/// <see cref="M:LibTmux.FSharp.Pane.select" /></description>
/// </item>
/// <item>
/// <description>Title: <see cref="M:LibTmux.FSharp.Pane.setTitle" /></description>
/// </item>
/// </list>
/// <para>
/// <b>Restarting and ending.</b> Respawning starts the pane's program again, and
/// tmux refuses a pane whose program is still running unless
/// <c>KillExistingProcess</c> is set. Killing takes the program in the pane with
/// it, and leaves off the core's <c>allExcept</c>. Clearing history leaves what
/// the screen shows.
/// </para>
/// <para>
/// <see cref="M:LibTmux.FSharp.Pane.respawn" />,
/// <see cref="M:LibTmux.FSharp.Pane.kill" />,
/// <see cref="M:LibTmux.FSharp.Pane.clearHistory" />
/// </para>
/// <para>
/// The rest of a pane is on the core <c>LibTmux.Pane</c>, which F# calls like any
/// .NET type: the pane's options and hooks, copy mode, pasting, and the raw
/// command through <c>ExecuteCommandAsync</c>.
/// </para>
/// </remarks>
[<RequireQualifiedAccess>]
module Pane =
    /// <summary>Reads the captured working directory, preserving an empty string.</summary>
    /// <exception cref="T:LibTmux.IncompleteSnapshotException">The path field was not captured.</exception>
    val currentPath: pane: LibTmux.Pane -> string option

    /// <summary>Reads the captured command name, preserving an empty string.</summary>
    /// <exception cref="T:LibTmux.IncompleteSnapshotException">The command field was not captured.</exception>
    val currentCommand: pane: LibTmux.Pane -> string option

    /// <summary>Captures pane contents using the supplied core request.</summary>
    val capture:
        cancellationToken: CancellationToken ->
        request: CapturePaneRequest ->
        pane: LibTmux.Pane ->
            Task<IReadOnlyList<string>>

    /// <summary>Captures the rows currently visible on the pane's screen.</summary>
    val captureVisible: cancellationToken: CancellationToken -> pane: LibTmux.Pane -> Task<IReadOnlyList<string>>

    /// <summary>Reads what the pane printed since a position, and where this read finished.</summary>
    /// <remarks>
    /// The core's <c>Pane.ReadOutputSinceAsync</c>. Start with <c>None</c>, which returns no lines and a
    /// position; pass each result's <c>Position</c> to the next read. <c>LinesMissed</c> says scrollback
    /// dropped output first. This is the MCP server's <c>capture_since</c>.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">The position came from another pane.</exception>
    /// <exception cref="T:LibTmux.TmuxPaneException">The pane runs a different program than when the position was taken, or a read without a position found its program exited.</exception>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux no longer has the pane.</exception>
    val readSince:
        cancellationToken: CancellationToken ->
        position: PaneOutputPosition option ->
        pane: LibTmux.Pane ->
            Task<PaneOutputSince>

    /// <summary>Returns the first visible row showing the text, counted from 1, or None.</summary>
    /// <remarks>tmux searches only the rows on screen. Capture the history and filter its lines to search further back.</remarks>
    /// <exception cref="T:System.ArgumentException">The text cannot be written as a tmux format.</exception>
    val findOnScreen:
        cancellationToken: CancellationToken -> search: ScreenSearch -> pane: LibTmux.Pane -> Task<int option>

    /// <summary>Waits for a line the pane prints to contain the text.</summary>
    /// <remarks>
    /// Text already on screen ends the wait at once as <c>PresentAtEntry</c>.
    /// The wait sleeps on the pane's own output from tmux 3.7 and polls on
    /// earlier releases, and ends early when the pane's program exits or a
    /// full-screen program starts.
    /// Running out of time returns the outcome <c>TimedOut</c>; only <c>Mirror.waitUntil</c> raises instead.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">The text is empty or spans lines.</exception>
    /// <exception cref="T:LibTmux.TmuxPaneException">The pane's program had already exited.</exception>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux no longer has the pane.</exception>
    val waitForText:
        cancellationToken: CancellationToken ->
        timeout: TimeSpan ->
        text: string ->
        pane: LibTmux.Pane ->
            Task<PaneWaitResult>

    /// <summary>Waits as the request describes: patterns, stop patterns, or any output.</summary>
    /// <remarks>Running out of time returns the outcome <c>TimedOut</c>; only <c>Mirror.waitUntil</c> raises instead.</remarks>
    /// <exception cref="T:LibTmux.TmuxPaneException">The pane's program had already exited.</exception>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux no longer has the pane.</exception>
    val waitFor:
        cancellationToken: CancellationToken -> request: PaneWaitRequest -> pane: LibTmux.Pane -> Task<PaneWaitResult>

    /// <summary>Types a line, presses Enter, and waits for a later line to contain the text.</summary>
    /// <remarks>
    /// The screen before the line is typed never ends the wait, and the
    /// shell's echo of the line is discounted: waiting for <c>done</c> after
    /// typing <c>echo done</c> waits for the command's output. Prefer this to
    /// <c>sendKeys</c> followed by <c>waitForText</c>, which can match the
    /// typed line itself.
    /// Running out of time returns the outcome <c>TimedOut</c>; only <c>Mirror.waitUntil</c> raises instead.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">The text is empty or spans lines.</exception>
    /// <exception cref="T:LibTmux.TmuxPaneException">The pane's program had already exited, or the pane changed during every read until the timeout, so nothing was sent.</exception>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux no longer has the pane.</exception>
    val sendAndWait:
        cancellationToken: CancellationToken ->
        timeout: TimeSpan ->
        line: string ->
        text: string ->
        pane: LibTmux.Pane ->
            Task<PaneWaitResult>

    /// <summary>Sends keys as the request describes, then waits as the wait request describes.</summary>
    /// <remarks>
    /// As <c>sendAndWait</c>: only output after the keys counts, and literal
    /// text is discounted from it. Key names are not.
    /// Running out of time returns the outcome <c>TimedOut</c>; only <c>Mirror.waitUntil</c> raises instead.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">The wait names no pattern.</exception>
    /// <exception cref="T:LibTmux.TmuxPaneException">The pane's program had already exited, or the pane changed during every read until the timeout, so nothing was sent.</exception>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux no longer has the pane.</exception>
    val sendAndWaitFor:
        cancellationToken: CancellationToken ->
        keys: SendKeysRequest ->
        request: PaneWaitRequest ->
        pane: LibTmux.Pane ->
            Task<PaneWaitResult>

    /// <summary>Waits until a condition holds over the rows the pane shows, top to bottom.</summary>
    /// <remarks>
    /// The condition sees the whole screen each time the pane prints or changes state.
    /// Running out of time returns the outcome <c>TimedOut</c>; only <c>Mirror.waitUntil</c> raises instead.
    /// </remarks>
    /// <exception cref="T:LibTmux.TmuxPaneException">The pane's program had already exited.</exception>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux no longer has the pane.</exception>
    val waitUntil:
        cancellationToken: CancellationToken ->
        timeout: TimeSpan ->
        condition: (IReadOnlyList<string> -> bool) ->
        pane: LibTmux.Pane ->
            Task<PaneWaitResult>

    /// <summary>Runs a shell command in the pane and waits for its exit status and output.</summary>
    /// <remarks>
    /// The pane must sit at a POSIX shell prompt. A command still running at
    /// the timeout keeps running; the result reports <c>TimedOut</c>. A command
    /// that prints more than scrollback holds reports <c>LinesMissed</c>, and its
    /// <c>Output</c> is then what the pane still showed.
    /// </remarks>
    /// <exception cref="T:LibTmux.TmuxVersionTooLowException">The server is older than tmux 3.4, which lacks exact named buffer deletion.</exception>
    /// <exception cref="T:LibTmux.TmuxPaneException">The pane is in a mode, not running a POSIX shell, or its program has exited; or it changed during every read before the command was sent.</exception>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux no longer has the pane.</exception>
    /// <exception cref="T:LibTmux.LibTmuxException">The command was sent and the run was cancelled or could not be observed; <c>TmuxFailure.MayHaveRun</c> matches it, and the pane needs inspecting before a retry.</exception>
    val run:
        cancellationToken: CancellationToken ->
        timeout: TimeSpan ->
        command: string ->
        pane: LibTmux.Pane ->
            Task<PaneRunResult>

    /// <summary>Types a line into the pane as literal text, then presses Enter.</summary>
    /// <exception cref="T:System.ArgumentException">The line contains NUL.</exception>
    /// <exception cref="T:LibTmux.LibTmuxException">The text was sent but Enter failed; whether tmux pressed it is unknown, so do not send the line again.</exception>
    val sendLine: cancellationToken: CancellationToken -> line: string -> pane: LibTmux.Pane -> Task

    /// <summary>Types text into the pane literally, without pressing Enter.</summary>
    /// <exception cref="T:System.ArgumentException">The text contains NUL.</exception>
    val sendText: cancellationToken: CancellationToken -> text: string -> pane: LibTmux.Pane -> Task

    /// <summary>Presses Enter in the pane and returns a refreshed handle.</summary>
    val sendEnter: cancellationToken: CancellationToken -> pane: LibTmux.Pane -> Task<LibTmux.Pane>

    /// <summary>Presses one typed tmux key.</summary>
    /// <remarks>Validates modifier characters (no whitespace or control characters), function-key range (<c>F1</c>–<c>F12</c>), and non-blank <c>Key.Named</c> values without whitespace or control characters before dispatch. Cancellation can occur after dispatch; it does not undo the key.</remarks>
    /// <exception cref="T:System.ArgumentException">A modifier character is whitespace or a control character, or a named key is blank or contains whitespace or control characters.</exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">A function key number is outside <c>1..12</c>.</exception>
    val pressKey: cancellationToken: CancellationToken -> key: Key -> pane: LibTmux.Pane -> Task

    /// <summary>Sends text or key names according to the request's literal and Enter settings.</summary>
    /// <remarks>Cancellation can occur after dispatch; it does not undo sent keys.</remarks>
    val sendKeys: cancellationToken: CancellationToken -> request: SendKeysRequest -> pane: LibTmux.Pane -> Task

    /// <summary>Splits the pane and returns the new pane handle.</summary>
    /// <remarks>
    /// Full-flag operations (<c>Pane.split</c>, <c>Pane.resize</c>, <c>Pane.swap</c>,
    /// <c>Pane.respawn</c>, <c>Pane.sendKeys</c>, <c>Pane.waitFor</c>, and
    /// <c>Pane.sendAndWaitFor</c>) intentionally accept core request records as
    /// escape hatches rather than duplicating multi-field DTOs. Cancellation can
    /// leave the split applied; do not retry automatically.
    /// </remarks>
    val split:
        cancellationToken: CancellationToken -> request: SplitPaneRequest -> pane: LibTmux.Pane -> Task<LibTmux.Pane>

    /// <summary>Splits the pane using a <c>SplitSpec</c> and returns the new pane handle.</summary>
    /// <exception cref="T:System.ArgumentOutOfRangeException">The split size is out of range.</exception>
    val splitWith: cancellationToken: CancellationToken -> spec: SplitSpec -> pane: LibTmux.Pane -> Task<LibTmux.Pane>

    /// <summary>Makes the pane its window's active pane, and returns a handle carrying the state afterwards.</summary>
    /// <remarks>The core's <c>Pane.SelectAsync</c> without a request; pass one to it to move by direction or keep the window's last pane.</remarks>
    val select: cancellationToken: CancellationToken -> pane: LibTmux.Pane -> Task<LibTmux.Pane>

    /// <summary>Kills the pane and the program in it.</summary>
    /// <remarks>The core's <c>Pane.KillAsync</c> without <c>allExcept</c>.</remarks>
    val kill: cancellationToken: CancellationToken -> pane: LibTmux.Pane -> Task

    /// <summary>Sets the pane's title and returns a handle carrying it.</summary>
    val setTitle: cancellationToken: CancellationToken -> title: string -> pane: LibTmux.Pane -> Task<LibTmux.Pane>

    /// <summary>Resizes the pane as the request says, and returns a handle carrying the state afterwards.</summary>
    val resize:
        cancellationToken: CancellationToken -> request: ResizePaneRequest -> pane: LibTmux.Pane -> Task<LibTmux.Pane>

    /// <summary>Resizes the pane to explicit width and/or height using <c>PaneSize</c> and returns a refreshed handle.</summary>
    /// <exception cref="T:System.ArgumentOutOfRangeException">A cell count is less than 1 or a percentage is outside <c>1..100</c>.</exception>
    val resizeTo:
        cancellationToken: CancellationToken ->
        width: PaneSize option ->
        height: PaneSize option ->
        pane: LibTmux.Pane ->
            Task<LibTmux.Pane>

    /// <summary>Swaps the pane with another, as the request names it.</summary>
    val swap: cancellationToken: CancellationToken -> request: SwapPaneRequest -> pane: LibTmux.Pane -> Task

    /// <summary>Starts the pane's program again as the request says.</summary>
    /// <remarks>
    /// The core's <c>Pane.RespawnAsync</c>. tmux refuses a pane whose program is still running unless
    /// <c>KillExistingProcess</c> is set, which kills that program first.
    /// </remarks>
    val respawn: cancellationToken: CancellationToken -> request: RespawnRequest -> pane: LibTmux.Pane -> Task

    /// <summary>Clears the pane's scrollback history; what the screen shows stays.</summary>
    val clearHistory: cancellationToken: CancellationToken -> pane: LibTmux.Pane -> Task

/// <summary>Runs programs in panes the library creates and owns.</summary>
/// <remarks>
/// <para>
/// A program is described by the core <c>ProgramOptions</c>, such as
/// <c>ProgramOptions("printf", [ "%s\n"; "two words" ])</c>: the executable and
/// its arguments reach the program as written, with no shell in between. It
/// runs in a session of its own, and its owner removes the program's pane and
/// nothing else.
/// </para>
/// <para>
/// <c>run</c> and <c>withProgram</c> remove that pane before they return,
/// whether the work finished, failed or was cancelled. <c>spawn</c> hands the
/// owner to the caller, who disposes it, as with <c>use</c> in a task. The
/// rest of an owner is on the core <c>LibTmux.OwnedProgram</c>: its <c>Pane</c>
/// for input, <c>CaptureAsync</c> and <c>TerminateAsync</c>.
/// </para>
/// <para>versionadded: 0.6.0</para>
/// </remarks>
[<RequireQualifiedAccess>]
module OwnedProgram =
    /// <summary>Starts a program and gives the caller its owner.</summary>
    /// <remarks>The core's <c>Server.RunProgramAsync</c>. Dispose the owner to remove the program and its pane.</remarks>
    /// <exception cref="T:LibTmux.TmuxVersionTooLowException">The server is older than tmux 3.6.</exception>
    val spawn:
        cancellationToken: CancellationToken ->
        options: ProgramOptions ->
        server: LibTmux.Server ->
            Task<LibTmux.OwnedProgram>

    /// <summary>Waits for a program to exit and reports how it ended; match <c>ProgramRun</c> on the result.</summary>
    /// <remarks>
    /// The core's <c>OwnedProgram.WaitAsync</c>. The wait only observes: running out of time or being
    /// cancelled leaves the program running and its owner usable.
    /// </remarks>
    /// <exception cref="T:LibTmux.TmuxWaitTimeoutException">The program was still running when the time ran out.</exception>
    /// <exception cref="T:LibTmux.TmuxObjectNotFoundException">tmux no longer has the program's pane.</exception>
    /// <exception cref="T:LibTmux.TmuxPaneException">The pane was respawned and runs a process the owner did not start.</exception>
    val wait:
        cancellationToken: CancellationToken ->
        timeout: TimeSpan ->
        program: LibTmux.OwnedProgram ->
            Task<ProgramResult>

    /// <summary>Runs work against a program and removes the program before returning.</summary>
    /// <remarks>
    /// The core's <c>Server.WithProgramAsync</c>. The work receives the same cancellation token. Its
    /// failure is the one raised; a failure to remove the pane afterwards is kept in that
    /// exception's <c>Data</c> under <c>LibTmux.CleanupFailure</c>.
    /// </remarks>
    /// <exception cref="T:LibTmux.TmuxVersionTooLowException">The server is older than tmux 3.6.</exception>
    val withProgram:
        cancellationToken: CancellationToken ->
        options: ProgramOptions ->
        work: (CancellationToken -> LibTmux.OwnedProgram -> Task<'T>) ->
        server: LibTmux.Server ->
            Task<'T>

    /// <summary>Runs a program to its exit and removes it; match <c>ProgramRun</c> on the result.</summary>
    /// <remarks>A program still running when the time runs out is sent <c>SIGTERM</c> and its pane is removed.</remarks>
    /// <exception cref="T:LibTmux.TmuxWaitTimeoutException">The program was still running when the time ran out.</exception>
    /// <exception cref="T:LibTmux.TmuxVersionTooLowException">The server is older than tmux 3.6.</exception>
    val run:
        cancellationToken: CancellationToken ->
        timeout: TimeSpan ->
        options: ProgramOptions ->
        server: LibTmux.Server ->
            Task<ProgramResult>

/// <summary>Reads and writes options through keys that know their value's type.</summary>
/// <remarks>
/// Pass the options of the scope the option belongs to, such as
/// <c>session.Options</c> for <c>TmuxOptionKey.HistoryLimit</c>. Declare other keys
/// with <c>TmuxOptionKey.Text</c>, <c>Number</c> or <c>Flag</c>.
/// </remarks>
[<RequireQualifiedAccess>]
module Options =
    /// <summary>Reads the value an option has in a scope, set there or inherited, as its key's type.</summary>
    /// <exception cref="T:LibTmux.TmuxOptionException">tmux rejected the name, reported no value, or reported one the key cannot read.</exception>
    val get: cancellationToken: CancellationToken -> key: TmuxOptionKey<'T> -> options: TmuxOptions -> Task<'T>

    /// <summary>Sets an option in a scope from a value of its key's type.</summary>
    /// <exception cref="T:LibTmux.TmuxOptionException">tmux rejected the name or the value.</exception>
    val set: cancellationToken: CancellationToken -> key: TmuxOptionKey<'T> -> value: 'T -> options: TmuxOptions -> Task

    /// <summary>Reads one option from this scope by name, returning None when unset here.</summary>
    /// <remarks>
    /// Sends <c>show-options -q</c> without <c>-A</c>, so inherited values are
    /// not returned and unknown, ambiguous, or out-of-scope names return
    /// <c>None</c> rather than raising.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">The option name is blank.</exception>
    val tryGetRaw:
        cancellationToken: CancellationToken -> name: string -> options: TmuxOptions -> Task<TmuxOption option>

    /// <summary>Sets one option in this scope by name and raw string value.</summary>
    /// <exception cref="T:System.ArgumentException">The option name is blank.</exception>
    /// <exception cref="T:LibTmux.TmuxOptionException">tmux rejected the option or its value.</exception>
    val setRaw:
        cancellationToken: CancellationToken ->
        name: string ->
        value: string ->
        options: TmuxOptions ->
            Task<TmuxOptionValue>

    /// <summary>Unsets one option in this scope by name.</summary>
    /// <exception cref="T:System.ArgumentException">The option name is blank.</exception>
    /// <exception cref="T:LibTmux.TmuxOptionException">tmux rejected the option name.</exception>
    val unset: cancellationToken: CancellationToken -> name: string -> options: TmuxOptions -> Task

/// <summary>Builds commands tmux runs together, each acting on what the one before made.</summary>
/// <remarks>
/// <para>
/// tmux moves its current target as a chain runs: <c>newWindow</c> makes the
/// new window current, a following split splits its pane, and a following
/// <c>sendLine</c> types into the pane that split made. No step after the
/// first names a target, so a chain needs no round trip to learn the id of
/// what it just created.
/// </para>
/// <para>
/// A chain is a core <c>TmuxChain</c>: each step returns a new one, building
/// reads nothing, and <c>run</c> sends every command in one tmux invocation.
/// <c>add</c> appends any command, such as a typed request's <c>ToCommand</c>.
/// </para>
/// </remarks>
[<RequireQualifiedAccess>]
module Chain =
    /// <summary>Starts an empty chain against a server.</summary>
    /// <exception cref="T:System.InvalidOperationException">The server handle has no connection.</exception>
    val start: server: LibTmux.Server -> TmuxChain

    /// <summary>Adds a window to a session and makes it the one following steps act on.</summary>
    /// <remarks>It fails rather than reach another session when tmux restarted after the session was read.</remarks>
    val newWindow: session: LibTmux.Session -> name: string -> chain: TmuxChain -> TmuxChain

    /// <summary>Splits the current pane into a left and a right one; the right becomes current.</summary>
    val splitLeftRight: chain: TmuxChain -> TmuxChain

    /// <summary>Splits the current pane into a top and a bottom one; the bottom becomes current.</summary>
    val splitTopBottom: chain: TmuxChain -> TmuxChain

    /// <summary>Types a line into the current pane and presses Enter.</summary>
    /// <exception cref="T:System.ArgumentNullException"><paramref name="line" /> is null.</exception>
    val sendLine: line: string -> chain: TmuxChain -> TmuxChain

    /// <summary>Arranges the current window with a typed tmux layout; the chain checks the name before tmux sees it.</summary>
    /// <exception cref="T:System.ArgumentException">A custom layout string is blank, or <c>Chain.run</c> rejects an unrecognised custom layout string.</exception>
    /// <exception cref="T:LibTmux.TmuxUnsupportedOnReleaseException">A custom layout form requires a newer tmux release when <c>Chain.run</c> validates the chain.</exception>
    val setLayout: layout: Layout -> chain: TmuxChain -> TmuxChain

    /// <summary>Appends any command, such as a typed request's <c>ToCommand</c>.</summary>
    val add: command: TmuxCommand -> chain: TmuxChain -> TmuxChain

    /// <summary>Runs every command in one tmux invocation and returns tmux's combined answer.</summary>
    /// <remarks>Cancellation after dispatch does not undo commands tmux already ran.</remarks>
    val run: cancellationToken: CancellationToken -> chain: TmuxChain -> Task<TmuxCommandResult>
