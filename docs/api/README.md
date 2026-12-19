# API reference

Generated from compiler symbols and their XML summaries. Only public
source declarations render. Regenerate with
`uv run python scripts/docs/render_api_reference.py`.

See [choosing a mode](../modes/matrix.md) for how the three execution
modes differ.

## Types

| Member | Summary |
|---|---|
| `LibTmux.AttachSessionRequest` | Describes one attach-session invocation. |
| `LibTmux.BindKeyRequest` | Describes one bind-key invocation. |
| `LibTmux.CapturePanePosition` | Names one end of a capture range. |
| `LibTmux.CapturePaneRequest` | Describes one capture-pane invocation. |
| ``LibTmux.CapturedRelation`1`` | Holds the children a snapshot captured for one relation. |
| ``LibTmux.CapturedValue`1`` | Holds the one child a snapshot captured for a relation, if it read it. |
| `LibTmux.ChooseTreeRequest` | Describes one choose-tree invocation. |
| `LibTmux.ChooseTreeSort` | Names how a chooser orders its rows. |
| `LibTmux.Client` | Identifies a client and resolves what it is looking at. |
| `LibTmux.ClientAttachment` | What one client is looking at. |
| `LibTmux.CommandPromptRequest` | Describes one command-prompt invocation. |
| `LibTmux.ConfirmBeforeRequest` | Describes one confirm-before invocation. |
| `LibTmux.ControlModeCommandException` | Reports a command rejected by a live tmux control client. |
| `LibTmux.ControlModeSubscriptions` | Subscribes a control client to a format changing. |
| `LibTmux.CopyModeRequest` | Describes one copy-mode invocation. |
| `LibTmux.DisplayMenuRequest` | Describes one display-menu invocation. |
| `LibTmux.DisplayMessageRequest` | Describes one display-message invocation. |
| `LibTmux.DisplayPopupRequest` | Describes one display-popup invocation. |
| `LibTmux.FindWindowRequest` | Describes one find-window invocation. |
| `LibTmux.GetOptionRequest` | Describes one show-options invocation for a single option. |
| `LibTmux.GetOptionsRequest` | Describes one show-options invocation for every option in a scope. |
| `LibTmux.HookRequest` | Describes one hook to read, run, or unset. |
| `LibTmux.IControlModeSession` | A live tmux control client. |
| ``LibTmux.ITmuxRequest`1`` | A request that becomes one tmux command against a target. |
| `LibTmux.IfShellRequest` | Describes one if-shell invocation. |
| `LibTmux.IncompleteSnapshotException` | Thrown when a snapshot never captured the requested relation. |
| `LibTmux.InconsistentSnapshotException` | Reports contradictory topology in completed snapshot reads. |
| `LibTmux.LibTmuxException` | Provides the base exception for remote tmux failures. |
| `LibTmux.LibTmuxInfo` | Reports package identity and supported tmux range. |
| `LibTmux.LinkWindowRequest` | Describes one link-window invocation. |
| `LibTmux.ListBuffersRequest` | Describes one list-buffers invocation. |
| `LibTmux.ListHooksRequest` | Describes one show-hooks invocation. |
| `LibTmux.MovePaneRequest` | Describes one move-pane or join-pane invocation. |
| `LibTmux.MoveWindowRequest` | Describes one move-window invocation. |
| `LibTmux.NewPaneRequest` | Describes one new-pane invocation. |
| `LibTmux.NewSessionRequest` | Describes one new-session invocation. |
| `LibTmux.NewWindowRequest` | Describes one new-window invocation. |
| `LibTmux.OptionScope` | Defines tmux option scopes. |
| `LibTmux.OwnedServerScope` | Owns a server and stops it when disposed. |
| `LibTmux.OwnedSessionScope` | Owns a session and stops it when disposed. |
| `LibTmux.OwnedWindowScope` | Owns a window and stops it when disposed. |
| `LibTmux.Pane` | Represents an immutable pane handle and snapshot. |
| `LibTmux.PaneDirection` | Defines pane placement directions. |
| `LibTmux.PaneId` | Represents a generation-independent tmux pane identifier. |
| `LibTmux.PaneInputMode` | Names whether a pane accepts input. |
| `LibTmux.PaneObservation` | Narrows a control client's event stream to some panes, and ends it cleanly. |
| `LibTmux.PaneOutputPosition` | Where a read of a pane's output finished, so the next read returns only what is new. |
| `LibTmux.PaneOutputSince` | What a pane printed since a position, and where this read finished. |
| `LibTmux.PaneRunRequest` | Describes a shell command to run in a pane and wait for. |
| `LibTmux.PaneRunResult` | Describes how a command run in a pane ended. |
| `LibTmux.PaneSelectDirection` | Names which pane a selection moves to. |
| `LibTmux.PaneSwapDirection` | Names which neighbouring pane a swap uses. |
| `LibTmux.PaneWaitOutcome` | Names how a wait on a pane's rendered output ended. |
| `LibTmux.PaneWaitRequest` | Describes rendered output to wait for in a pane. |
| `LibTmux.PaneWaitResult` | Describes how a wait on a pane's rendered output ended. |
| `LibTmux.PasteBufferRequest` | Describes one paste-buffer invocation. |
| `LibTmux.PipePaneRequest` | Describes one pipe-pane invocation. |
| `LibTmux.PopupCloseMode` | Names when a popup closes on its own. |
| `LibTmux.PromptType` | What a command prompt is asking for. |
| `LibTmux.PsmuxCaptureOptions` | Chooses the psmux pane text that can be captured safely. |
| `LibTmux.PsmuxConnectionOptions` | Configures the bounded psmux query preview. |
| `LibTmux.PsmuxPane` | An immutable observation of one psmux pane. |
| `LibTmux.PsmuxServer` | Reads one isolated, single-session psmux namespace. |
| `LibTmux.PsmuxSession` | An immutable observation of the sole psmux session. |
| `LibTmux.PsmuxWindow` | An immutable observation of one psmux window. |
| `LibTmux.Query.QueryDocument` | One translated query predicate and its wire schema. |
| `LibTmux.Query.QueryEdgeParser` | Parses the one legacy lookup spelling this port still carries. |
| `LibTmux.Query.QueryExtensions` | Translates, compiles, and applies declarative query predicates. |
| `LibTmux.Query.QueryFieldCatalog` | Discovers the closed query vocabulary and its built-in entity bindings. |
| `LibTmux.Query.QueryFieldDescriptor` | Describes one field accepted by the current portable query schema. |
| ``LibTmux.Query.QueryPlan`1`` | An immutable query plan; inspecting it never reads tmux. |
| `LibTmux.Query.QueryPushdown` | Controls predicate evaluation inside tmux. |
| `LibTmux.Query.QueryRelationCardinality` | Names whether a captured query relation has one child or a collection. |
| ``LibTmux.Query.QueryResult`1`` | Ordered, read-only matches and the complete observation that produced them. |
| `LibTmux.Query.QueryTarget` | Names the tmux object a field or quantifier reads. |
| `LibTmux.Query.QueryValueKind` | Names the scalar value types accepted by the portable query vocabulary. |
| `LibTmux.ResizeDirection` | Defines pane resize directions. |
| `LibTmux.ResizePaneRequest` | Describes one resize-pane invocation. |
| `LibTmux.ResizeWindowRequest` | Describes one resize-window invocation. |
| `LibTmux.RespawnRequest` | Describes one respawn-window or respawn-pane invocation. |
| `LibTmux.RunShellRequest` | Describes one run-shell invocation. |
| `LibTmux.SelectLayoutMode` | Names a layout change that needs no layout string. |
| `LibTmux.SelectLayoutRequest` | Describes one select-layout invocation. |
| `LibTmux.SelectPaneRequest` | Describes one select-pane invocation. |
| `LibTmux.SendKeysRequest` | Describes keys and an optional following Enter for a pane. |
| `LibTmux.Server` | Represents an immutable server handle and snapshot. |
| `LibTmux.ServerAccessRequest` | Describes one server-access invocation. |
| `LibTmux.ServerConnectionOptions` | Configures a tmux server connection without mutating process-wide state. |
| `LibTmux.ServerGeneration` | Identifies one tmux daemon generation. |
| `LibTmux.ServerMirror` | A live copy of one tmux server's sessions, windows, panes and clients, rebuilt whenever tmux announces a change. |
| `LibTmux.ServerMirrorView` | One state of a mirrored server. |
| `LibTmux.Session` | Represents an immutable session handle and snapshot. |
| `LibTmux.SessionCreationResult` | A created session and the initial child identities reported by its creation command. |
| `LibTmux.SessionId` | Represents a generation-independent tmux session identifier. |
| `LibTmux.SessionWindowEdge` | Places one window at one index inside one session. |
| `LibTmux.SetHookRequest` | Describes one set-hook invocation. |
| `LibTmux.SetHooksRequest` | Describes setting several entries of one hook. |
| `LibTmux.SetOptionRequest` | Describes one set-option invocation. |
| `LibTmux.ShowMessagesMode` | What show-messages should list. |
| `LibTmux.SnapshotDepth` | Names how far down the tmux hierarchy a snapshot captured. |
| `LibTmux.SnapshotMetadata` | Describes the interval and scope of one successful hierarchy acquisition. |
| `LibTmux.SplitPaneRequest` | Describes one split-window invocation. |
| `LibTmux.StaleServerGenerationException` | Reports a stale server generation. |
| `LibTmux.SwapPaneRequest` | Describes one swap-pane invocation. |
| `LibTmux.TmuxBuffer` | One tmux paste buffer. |
| `LibTmux.TmuxBuffers` | The paste buffers of one server. |
| `LibTmux.TmuxChain` | Commands tmux runs together, in one process. |
| `LibTmux.TmuxChaining` | Runs a request on its own, as a chain of one command. |
| `LibTmux.TmuxCleanupException` | Reports a failure to clean up a canceled tmux client. |
| `LibTmux.TmuxClientDetachedNotification` | A client detached (%client-detached). |
| `LibTmux.TmuxClientSessionChangedNotification` | Another client switched sessions (%client-session-changed). |
| `LibTmux.TmuxColorMode` | Defines the tmux client color mode. |
| `LibTmux.TmuxCommand` | One tmux command and the arguments it carries. |
| `LibTmux.TmuxCommandException` | Reports a command-policy failure. |
| `LibTmux.TmuxCommandNotFoundException` | Reports a missing tmux executable. |
| `LibTmux.TmuxCommandResult` | Contains the inspectable result of one raw tmux command. |
| `LibTmux.TmuxDiagnostics` | Names the diagnostic sources this library publishes. |
| `LibTmux.TmuxDispatchState` | Says whether a failed command reached tmux, which is what decides if retrying is safe. |
| `LibTmux.TmuxEnvironment` | The environment tmux gives to the processes it spawns. |
| `LibTmux.TmuxEnvironmentEntry` | One variable in a tmux environment. |
| `LibTmux.TmuxEvent` | One thing a tmux control client reported without being asked. |
| `LibTmux.TmuxEventsDroppedEvent` | Reports notifications discarded because the bounded event buffer was full. |
| `LibTmux.TmuxExitEvent` | The control client ended. |
| `LibTmux.TmuxHook` | One hook and every command it runs. |
| `LibTmux.TmuxHookEntry` | One command a hook runs, and where it sits in the order. |
| `LibTmux.TmuxHooks` | The hooks of one server, session, window, or pane. |
| `LibTmux.TmuxInterceptor` | Wraps one tmux invocation: observe it, retry it, refuse it, or answer it. |
| `LibTmux.TmuxInvocation` | One tmux invocation, as a sees it. |
| `LibTmux.TmuxKeys` | The key bindings of one server. |
| `LibTmux.TmuxLayoutChangedNotification` | A window's layout changed (%layout-change). |
| `LibTmux.TmuxMenuItem` | One line of a tmux menu. |
| `LibTmux.TmuxNotification` | A parsed control-mode notification emitted by tmux. |
| `LibTmux.TmuxNotificationEvent` | A notification emitted by tmux outside pane output, pause, continue, and exit. |
| `LibTmux.TmuxObjectNotFoundException` | Reports a missing tmux object. |
| `LibTmux.TmuxOperationCanceledException` | Reports cancellation after a tmux client started. |
| `LibTmux.TmuxOption` | One option, with its array index when tmux gave it one. |
| `LibTmux.TmuxOptionException` | Thrown when tmux refuses an option name or value. |
| `LibTmux.TmuxOptionKey` | Declares typed option keys, and names the ones whose type every supported tmux shares. |
| ``LibTmux.TmuxOptionKey`1`` | A tmux option and the .NET type its value reads as. |
| `LibTmux.TmuxOptionState` | What tmux reported for an option. |
| `LibTmux.TmuxOptionValue` | One option value as tmux reported it. |
| `LibTmux.TmuxOptions` | The options of one server, session, window, or pane. |
| `LibTmux.TmuxOutputEvent` | Bytes a pane wrote. |
| `LibTmux.TmuxPaneContinuedEvent` | tmux resumed sending a pane's output to this client. |
| `LibTmux.TmuxPaneException` | Thrown when a pane operation is refused before tmux sees it. |
| `LibTmux.TmuxPaneGoneEvent` | The pane a stream was watching left its window's arrangement. |
| `LibTmux.TmuxPaneModeChangedNotification` | A pane entered or left a mode (%pane-mode-changed). |
| `LibTmux.TmuxPanePausedEvent` | tmux stopped sending a pane's output to this client. |
| `LibTmux.TmuxPasteBufferChangedNotification` | A paste buffer changed (%paste-buffer-changed). |
| `LibTmux.TmuxPasteBufferDeletedNotification` | A paste buffer was deleted (%paste-buffer-deleted). |
| `LibTmux.TmuxProtocolException` | Reports an answer from tmux this library could not read. |
| `LibTmux.TmuxSessionChangedNotification` | The control client switched sessions (%session-changed). |
| `LibTmux.TmuxSessionExistsException` | Thrown when a session name is already taken. |
| `LibTmux.TmuxSessionRenamedNotification` | A session was renamed (%session-renamed). |
| `LibTmux.TmuxSessionWindowChangedNotification` | A session's active window changed (%session-window-changed). |
| `LibTmux.TmuxSessionsChangedNotification` | The set of sessions changed (%sessions-changed). |
| `LibTmux.TmuxSize` | Represents a positive tmux extent in cells or as a percentage (1 to 100). |
| `LibTmux.TmuxSubscriptionChangedNotification` | A control-mode format subscription changed (%subscription-changed). |
| `LibTmux.TmuxTransportException` | Reports a process-transport failure. |
| `LibTmux.TmuxTransportMode` | Defines how one-shot commands reach a tmux server. |
| `LibTmux.TmuxUnsupportedOnReleaseException` | Reports a command or feature that is unsafe or unavailable on the running tmux release. |
| `LibTmux.TmuxVersion` | Represents one lossless parsed tmux version. |
| `LibTmux.TmuxVersionTooLowException` | Reports an unsupported tmux version. |
| `LibTmux.TmuxWait` | Waits for tmux to reach a state instead of sleeping. |
| `LibTmux.TmuxWaitChannel` | An open wait on a tmux wait-for channel. |
| `LibTmux.TmuxWaitMode` | What to do with a wait-for channel. |
| `LibTmux.TmuxWaitTimeoutException` | Reports an expired bounded wait. |
| `LibTmux.TmuxWindowAddedNotification` | A window was added (%window-add or %unlinked-window-add). |
| `LibTmux.TmuxWindowClosedNotification` | A window was closed (%window-close or %unlinked-window-close). |
| `LibTmux.TmuxWindowException` | Thrown when a window operation is refused before tmux sees it. |
| `LibTmux.TmuxWindowPaneChangedNotification` | A window's active pane changed (%window-pane-changed). |
| `LibTmux.TmuxWindowRenamedNotification` | A window was renamed (%window-renamed or %unlinked-window-renamed). |
| `LibTmux.UnbindKeyRequest` | Describes one unbind-key invocation. |
| `LibTmux.UnsafeTmuxFilter` | A tmux filter expression passed through without translation. |
| `LibTmux.UnsetOptionRequest` | Describes one set-option -u invocation. |
| `LibTmux.UnsupportedQueryExpressionException` | Thrown when an expression cannot be translated to a query. |
| `LibTmux.WaitForRequest` | Describes one wait-for invocation. |
| `LibTmux.Window` | Represents an immutable window handle and snapshot. |
| `LibTmux.WindowCreationResult` | A created window and the initial pane identity reported by its creation command. |
| `LibTmux.WindowDirection` | Defines relative window placement. |
| `LibTmux.WindowEntityKey` | Identifies one window linked into one session. |
| `LibTmux.WindowId` | Represents a generation-independent tmux window identifier. |
| `LibTmux.WindowResizeMode` | Names how a window is resized against its clients. |
| `LibTmux.WindowRotationDirection` | Names which way a window's panes rotate. |

## Methods

| Member | Summary |
|---|---|
| `LibTmux.AttachSessionRequest.ToCommand(LibTmux.Session)` | Returns an attach request as one tmux command. |
| `LibTmux.BindKeyRequest.#ctor(System.String,System.Collections.Generic.IReadOnlyList{System.String})` | Initializes a key binding. |
| `LibTmux.BindKeyRequest.ToCommand` | Returns a key-binding request as one tmux command. |
| `LibTmux.CapturePanePosition.#ctor(System.Int32)` | Initializes a position at one line. |
| `LibTmux.CapturePaneRequest.ToCommand(LibTmux.Pane)` | Returns a capture request as one tmux command. |
| ``LibTmux.CapturedRelation`1.GetEnumerator`` | Inherits the base member contract. |
| ``LibTmux.CapturedRelation`1.OrEmpty`` | Returns the captured children, or an empty list when unread. |
| ``LibTmux.CapturedValue`1.OrNull`` | Gets the captured child, or null when the snapshot never read it. |
| ``LibTmux.CapturedValue`1.TryGetValue(`0@)`` | Tries to read the captured child. |
| `LibTmux.ChooseTreeRequest.ToCommand(LibTmux.Pane)` | Returns a chooser request as one tmux command. |
| `LibTmux.Client.Equals(LibTmux.Client)` | Inherits the base member contract. |
| `LibTmux.Client.Equals(System.Object)` | Inherits the base member contract. |
| `LibTmux.Client.GetAsync(LibTmux.Server,System.String,System.Threading.CancellationToken)` | Reads one client by name. |
| `LibTmux.Client.GetAttachedPaneAsync(System.Threading.CancellationToken)` | Reads the pane this client has active now. |
| `LibTmux.Client.GetAttachedSessionAsync(System.Threading.CancellationToken)` | Reads the session this client is attached to now. |
| `LibTmux.Client.GetAttachedWindowAsync(System.Threading.CancellationToken)` | Reads the window this client is showing now. |
| `LibTmux.Client.GetHashCode` | Inherits the base member contract. |
| `LibTmux.Client.RefreshAsync(System.Threading.CancellationToken)` | Re-reads this client from tmux. |
| `LibTmux.Client.ResolveAttachmentAsync(System.Threading.CancellationToken)` | Reads where this client is looking now. |
| `LibTmux.Client.op_Equality(LibTmux.Client,LibTmux.Client)` | Reports whether two handles name the same client. |
| `LibTmux.Client.op_Inequality(LibTmux.Client,LibTmux.Client)` | Reports whether two handles name different clients. |
| `LibTmux.ClientAttachment.#ctor(LibTmux.Session,LibTmux.Window,LibTmux.Pane)` | What one client is looking at. |
| `LibTmux.CommandPromptRequest.#ctor(System.String)` | Initializes a command prompt. |
| `LibTmux.CommandPromptRequest.ToCommand(LibTmux.Server)` | Returns a prompt request as one tmux command. |
| `LibTmux.ConfirmBeforeRequest.#ctor(System.Collections.Generic.IReadOnlyList{System.String})` | Initializes a confirmation. |
| `LibTmux.ConfirmBeforeRequest.ToCommand(LibTmux.Server)` | Returns a confirmation request as one tmux command. |
| `LibTmux.ControlModeCommandException.#ctor(System.String,LibTmux.TmuxCommand,System.Collections.Generic.IReadOnlyList{System.String},System.Collections.Generic.IReadOnlyList{System.String},System.Exception)` | Initializes a control-mode command exception. |
| `LibTmux.ControlModeSubscriptions.SubscribeSessionAsync(LibTmux.IControlModeSession,System.String,System.String,System.Threading.CancellationToken)` | Subscribes to a session-scoped format changing. |
| `LibTmux.CopyModeRequest.ToCommand(LibTmux.Pane)` | Returns a copy-mode request as one tmux command. |
| `LibTmux.DisplayMenuRequest.#ctor(System.Collections.Generic.IReadOnlyList{LibTmux.TmuxMenuItem})` | Initializes a menu. |
| `LibTmux.DisplayMenuRequest.ToCommand(LibTmux.Server)` | Returns a menu request as one tmux command. |
| `LibTmux.DisplayMessageRequest.ToCommand(LibTmux.Server)` | Returns a message request as one tmux command. |
| `LibTmux.DisplayPopupRequest.ToCommand(LibTmux.Pane)` | Returns a popup request as one tmux command. |
| `LibTmux.FindWindowRequest.#ctor(System.String)` | Initializes a window-search request. |
| `LibTmux.FindWindowRequest.ToCommand(LibTmux.Pane)` | Returns a window-search request as one tmux command. |
| `LibTmux.GetOptionRequest.#ctor(System.String)` | Initializes a request for one option. |
| `LibTmux.GetOptionRequest.ToCommand(LibTmux.TmuxOptions)` | Returns a named option read as one tmux command. |
| `LibTmux.GetOptionsRequest.ToCommand(LibTmux.TmuxOptions)` | Returns a whole-scope option read as one tmux command. |
| `LibTmux.HookRequest.#ctor(System.String)` | Initializes a request naming one hook. |
| `LibTmux.IControlModeSession.SendAsync(LibTmux.TmuxCommand,System.Threading.CancellationToken)` | Runs one command on this client and reads what it answered. |
| ``LibTmux.ITmuxRequest`1.ToCommand(`0)`` | Returns this request as one tmux command. |
| `LibTmux.IfShellRequest.#ctor(System.String,System.Collections.Generic.IReadOnlyList{System.String})` | Initializes a conditional command. |
| `LibTmux.IfShellRequest.ToCommand` | Returns a conditional request as one tmux command. |
| `LibTmux.IncompleteSnapshotException.#ctor(System.String,LibTmux.SnapshotDepth)` | Initializes the exception for one uncaptured relation. |
| `LibTmux.InconsistentSnapshotException.#ctor(System.String,LibTmux.SnapshotDepth,LibTmux.ServerGeneration)` | Initializes a failure for one unsuccessful hierarchy acquisition. |
| `LibTmux.LibTmuxException.#ctor(System.String,LibTmux.TmuxDispatchState,System.Exception)` | Initializes a LibTmux exception that knows whether tmux ran the command. |
| `LibTmux.LibTmuxException.#ctor(System.String,System.Exception)` | Initializes a LibTmux exception whose dispatch state is unknown. |
| `LibTmux.LinkWindowRequest.#ctor(System.String)` | Initializes a window-link request. |
| `LibTmux.LinkWindowRequest.ToCommand(LibTmux.Window)` | Returns a link request as one tmux command. |
| `LibTmux.ListBuffersRequest.ToCommand` | Returns a buffer-listing request as one tmux command. |
| `LibTmux.ListHooksRequest.ToCommand(LibTmux.TmuxHooks)` | Returns a hook listing as one tmux command. |
| `LibTmux.MovePaneRequest.#ctor(System.String)` | Initializes a pane-move request. |
| `LibTmux.MovePaneRequest.ToCommand(LibTmux.Pane)` | Returns a pane-move request as one tmux command. |
| `LibTmux.MoveWindowRequest.ToCommand(LibTmux.Window)` | Returns a window-move request as one tmux command. |
| `LibTmux.NewPaneRequest.ToCommand(LibTmux.Pane)` | Returns a floating-pane request as one tmux command. |
| `LibTmux.NewSessionRequest.ToCommand` | Returns a session request as one tmux command. |
| `LibTmux.NewWindowRequest.ToCommand(LibTmux.Session)` | Returns a window request as one tmux command. |
| `LibTmux.OwnedServerScope.DisposeAsync` | Stops the owned server. |
| `LibTmux.OwnedSessionScope.DisposeAsync` | Stops the owned session. |
| `LibTmux.OwnedWindowScope.DisposeAsync` | Stops the owned window. |
| `LibTmux.Pane.BreakAsync(System.String,System.Boolean,System.Threading.CancellationToken)` | Moves this pane out into a window of its own. |
| `LibTmux.Pane.CaptureAsync(LibTmux.CapturePaneRequest,System.Threading.CancellationToken)` | Reads the pane's contents. |
| `LibTmux.Pane.CaptureToBufferAsync(System.String,LibTmux.CapturePaneRequest,System.Threading.CancellationToken)` | Captures the pane's contents into a tmux buffer. |
| `LibTmux.Pane.ChooseBufferAsync(System.Threading.CancellationToken)` | Opens the buffer chooser in this pane. |
| `LibTmux.Pane.ChooseClientAsync(System.Threading.CancellationToken)` | Opens the client chooser in this pane. |
| `LibTmux.Pane.ChooseTreeAsync(LibTmux.ChooseTreeRequest,System.Threading.CancellationToken)` | Opens the session tree chooser in this pane. |
| `LibTmux.Pane.ClearAsync(System.Threading.CancellationToken)` | Clears the pane by running the shell's reset. |
| `LibTmux.Pane.ClearHistoryAsync(System.Boolean,System.Threading.CancellationToken)` | Drops the pane's scrollback history. |
| `LibTmux.Pane.CreatePaneAsync(LibTmux.NewPaneRequest,System.Threading.CancellationToken)` | Creates a floating pane against this one. |
| `LibTmux.Pane.DisplayMessageAsync(LibTmux.DisplayMessageRequest,System.Threading.CancellationToken)` | Shows a message on the client viewing this pane. |
| `LibTmux.Pane.DisplayPaneNumbersAsync(System.Nullable{System.TimeSpan},System.Boolean,System.Threading.CancellationToken)` | Shows the pane numbers on every client. |
| `LibTmux.Pane.DisplayPopupAsync(LibTmux.DisplayPopupRequest,System.Threading.CancellationToken)` | Shows a popup over the client viewing this pane. |
| `LibTmux.Pane.EnterClockModeAsync(System.Threading.CancellationToken)` | Puts the pane into clock mode. |
| `LibTmux.Pane.EnterCopyModeAsync(LibTmux.CopyModeRequest,System.Threading.CancellationToken)` | Puts the pane into copy mode. |
| `LibTmux.Pane.EnterCustomizeModeAsync(System.Threading.CancellationToken)` | Puts the pane into customize mode. |
| `LibTmux.Pane.Equals(LibTmux.Pane)` | Inherits the base member contract. |
| `LibTmux.Pane.Equals(System.Object)` | Inherits the base member contract. |
| `LibTmux.Pane.ExecuteCommandAsync(System.Collections.Generic.IReadOnlyList{System.String},System.String,System.Threading.CancellationToken)` | Executes one raw tmux command against this pane. |
| `LibTmux.Pane.FromEnvironmentAsync(System.Collections.Generic.IReadOnlyDictionary{System.String,System.String},System.Threading.CancellationToken)` | Returns the pane this process was spawned in. |
| `LibTmux.Pane.GetHashCode` | Inherits the base member contract. |
| `LibTmux.Pane.JoinAsync(LibTmux.MovePaneRequest,System.Threading.CancellationToken)` | Joins this pane into another window. |
| `LibTmux.Pane.KillAsync(System.Boolean,System.Threading.CancellationToken)` | Stops this pane. |
| `LibTmux.Pane.MoveAsync(LibTmux.MovePaneRequest,System.Threading.CancellationToken)` | Moves this pane to another position. |
| `LibTmux.Pane.OpenWindowFinderAsync(LibTmux.FindWindowRequest,System.Threading.CancellationToken)` | Opens the interactive window finder in this pane. |
| `LibTmux.Pane.PasteBufferAsync(LibTmux.PasteBufferRequest,System.Threading.CancellationToken)` | Pastes a tmux buffer into the pane. |
| `LibTmux.Pane.PipeAsync(LibTmux.PipePaneRequest,System.Threading.CancellationToken)` | Pipes the pane's input or output through a command. |
| `LibTmux.Pane.ReadOutputSinceAsync(LibTmux.PaneOutputPosition,System.Threading.CancellationToken)` | Reads what the pane has printed since a position, and where this read finished. |
| `LibTmux.Pane.RefreshAsync(System.Threading.CancellationToken)` | Re-reads this pane from tmux. |
| `LibTmux.Pane.ResetAsync(System.Threading.CancellationToken)` | Resets the pane's terminal state and drops its history. |
| `LibTmux.Pane.ResizeAsync(LibTmux.ResizePaneRequest,System.Threading.CancellationToken)` | Resizes this pane. |
| `LibTmux.Pane.RespawnAsync(LibTmux.RespawnRequest,System.Threading.CancellationToken)` | Restarts the command running in this pane. |
| `LibTmux.Pane.RunAsync(LibTmux.PaneRunRequest,System.Threading.CancellationToken)` | Runs a shell command in the pane and waits for its exit status. |
| `LibTmux.Pane.RunAsync(System.String,System.TimeSpan,System.Threading.CancellationToken)` | Runs a shell command in the pane and waits for its exit status. |
| `LibTmux.Pane.SelectAsync(LibTmux.SelectPaneRequest,System.Threading.CancellationToken)` | Selects this pane. |
| `LibTmux.Pane.SendEnterAsync(System.Threading.CancellationToken)` | Presses Enter in the pane. |
| `LibTmux.Pane.SendKeysAndWaitAsync(LibTmux.SendKeysRequest,LibTmux.PaneWaitRequest,System.Threading.CancellationToken)` | Sends keys to the pane and waits for what it prints in response. |
| `LibTmux.Pane.SendKeysAsync(LibTmux.SendKeysRequest,System.Threading.CancellationToken)` | Sends keys to the pane. |
| `LibTmux.Pane.SendPrefixAsync(System.Boolean,System.Threading.CancellationToken)` | Sends the configured prefix key to the pane. |
| `LibTmux.Pane.SendTextAndWaitAsync(System.String,System.String,System.TimeSpan,System.Threading.CancellationToken)` | Types a line, presses Enter, and waits for a later line to contain the text. |
| `LibTmux.Pane.SendTextAsync(System.String,System.Boolean,System.Threading.CancellationToken)` | Types text into the pane. |
| `LibTmux.Pane.SetHeightAsync(System.Int32,System.Threading.CancellationToken)` | Sets this pane's height. |
| `LibTmux.Pane.SetTitleAsync(System.String,System.Threading.CancellationToken)` | Sets this pane's title. |
| `LibTmux.Pane.SetWidthAsync(System.Int32,System.Threading.CancellationToken)` | Sets this pane's width. |
| `LibTmux.Pane.SplitAsync(LibTmux.SplitPaneRequest,System.Threading.CancellationToken)` | Splits this pane. |
| `LibTmux.Pane.SwapAsync(LibTmux.SwapPaneRequest,System.Threading.CancellationToken)` | Swaps this pane with another. |
| `LibTmux.Pane.WaitForTextAsync(LibTmux.PaneWaitRequest,System.Threading.CancellationToken)` | Waits until the pane prints output a request describes. |
| `LibTmux.Pane.WaitForTextAsync(System.String,System.TimeSpan,System.Threading.CancellationToken)` | Waits until the pane shows literal text. |
| `LibTmux.Pane.WaitUntilAsync(System.Func{System.Collections.Generic.IReadOnlyList{System.String},System.Boolean},System.TimeSpan,System.Threading.CancellationToken)` | Waits until a condition holds over the rows the pane shows. |
| `LibTmux.Pane.op_Equality(LibTmux.Pane,LibTmux.Pane)` | Reports whether two handles name the same pane. |
| `LibTmux.Pane.op_Inequality(LibTmux.Pane,LibTmux.Pane)` | Reports whether two handles name different panes. |
| `LibTmux.PaneId.#ctor(System.Int32)` | Initializes a pane identifier. |
| `LibTmux.PaneId.CompareTo(LibTmux.PaneId)` | Orders this identifier against another numerically. |
| `LibTmux.PaneId.Parse(System.ReadOnlySpan{System.Char})` | Parses a prefixed pane identifier from a span. |
| `LibTmux.PaneId.Parse(System.String)` | Parses a prefixed pane identifier. |
| `LibTmux.PaneId.ToString` | Returns the canonical prefixed identifier. |
| `LibTmux.PaneId.TryParse(System.ReadOnlySpan{System.Char},LibTmux.PaneId@)` | Tries to parse a prefixed pane identifier from a span. |
| `LibTmux.PaneId.TryParse(System.String,LibTmux.PaneId@)` | Tries to parse a prefixed pane identifier. |
| `LibTmux.PaneId.op_GreaterThan(LibTmux.PaneId,LibTmux.PaneId)` | Reports whether one identifier was handed out after another. |
| `LibTmux.PaneId.op_GreaterThanOrEqual(LibTmux.PaneId,LibTmux.PaneId)` | Reports whether one identifier was handed out no earlier than another. |
| `LibTmux.PaneId.op_LessThan(LibTmux.PaneId,LibTmux.PaneId)` | Reports whether one identifier was handed out before another. |
| `LibTmux.PaneId.op_LessThanOrEqual(LibTmux.PaneId,LibTmux.PaneId)` | Reports whether one identifier was handed out no later than another. |
| `LibTmux.PaneObservation.WatchAsync(LibTmux.IControlModeSession,LibTmux.Pane,System.Threading.CancellationToken)` | Watches one pane's output until it ends. |
| `LibTmux.PaneObservation.WatchAsync(LibTmux.IControlModeSession,System.Collections.Generic.IReadOnlyCollection{LibTmux.Pane},System.Threading.CancellationToken)` | Watches several panes' output through one control client until each has ended. |
| `LibTmux.PaneOutputSince.#ctor(System.Collections.Generic.IReadOnlyList{System.String},LibTmux.PaneOutputPosition,System.Boolean)` | What a pane printed since a position, and where this read finished. |
| `LibTmux.PaneRunRequest.#ctor(System.String)` | Initializes a run request. |
| `LibTmux.PaneRunRequest.Validate` | Validates the request without reading a pane or creating tmux resources. |
| `LibTmux.PaneRunResult.#ctor(System.Nullable{System.Int32},System.Boolean,System.Collections.Generic.IReadOnlyList{System.String},System.TimeSpan,System.Boolean,System.Boolean)` | Describes how a command run in a pane ended. |
| `LibTmux.PaneWaitRequest.FromTextPatterns(System.Collections.Generic.IReadOnlyList{System.String},System.Collections.Generic.IReadOnlyList{System.String},System.Boolean,System.Boolean)` | Builds a request from text patterns while retaining their original spelling. |
| `LibTmux.PaneWaitRequest.Validate` | Validates and copies bounded patterns before pane I/O. |
| `LibTmux.PaneWaitResult.#ctor(LibTmux.PaneWaitOutcome,System.String,System.TimeSpan)` | Describes how a wait on a pane's rendered output ended. |
| `LibTmux.PasteBufferRequest.ToCommand(LibTmux.Pane)` | Returns a paste request as one tmux command. |
| `LibTmux.PipePaneRequest.ToCommand(LibTmux.Pane)` | Returns a pane-piping request as one tmux command. |
| `LibTmux.PsmuxCaptureOptions.#ctor(System.Nullable{LibTmux.CapturePanePosition},System.Nullable{LibTmux.CapturePanePosition},System.Boolean,System.Boolean)` | Initializes a bounded psmux capture. |
| `LibTmux.PsmuxConnectionOptions.#ctor(System.String,System.String,System.String,System.String,Microsoft.Extensions.Logging.ILogger)` | Initializes one explicit psmux endpoint. |
| `LibTmux.PsmuxPane.CaptureAsync(LibTmux.PsmuxCaptureOptions,System.Threading.CancellationToken)` | Reads this pane's text through the audited capture subset. |
| `LibTmux.PsmuxServer.ConnectAsync(LibTmux.PsmuxConnectionOptions,System.Threading.CancellationToken)` | Connects to a separately provisioned psmux namespace. |
| `LibTmux.PsmuxServer.GetPanesAsync(System.Threading.CancellationToken)` | Reads every pane in the sole session. |
| `LibTmux.PsmuxServer.GetSessionAsync(System.Threading.CancellationToken)` | Reads the sole visible session. |
| `LibTmux.PsmuxServer.GetWindowsAsync(System.Threading.CancellationToken)` | Reads every window in the sole session. |
| `LibTmux.PsmuxServer.RefreshAsync(System.Threading.CancellationToken)` | Reconnects and returns a fresh server observation. |
| `LibTmux.PsmuxSession.GetPanesAsync(System.Threading.CancellationToken)` | Reads the session's current panes. |
| `LibTmux.PsmuxSession.GetWindowsAsync(System.Threading.CancellationToken)` | Reads the session's current windows. |
| `LibTmux.PsmuxWindow.GetPanesAsync(System.Threading.CancellationToken)` | Reads the window's current panes. |
| `LibTmux.Query.QueryEdgeParser.ParseNameContains(LibTmux.Query.QueryTarget,System.String)` | Parses a name__contains lookup into a query document. |
| `LibTmux.Query.QueryExtensions.CompileClient(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Compiles a client query document without reflection. |
| `LibTmux.Query.QueryExtensions.CompilePane(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Compiles a pane query document without reflection. |
| `LibTmux.Query.QueryExtensions.CompileSession(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Compiles a session query document without reflection. |
| `LibTmux.Query.QueryExtensions.CompileWindow(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Compiles a window query document without reflection. |
| ```LibTmux.Query.QueryExtensions.Compile``1(LibTmux.Query.QueryDocument)``` | Compiles a document into an in-memory predicate. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Client},LibTmux.Query.QueryDocument)` | Filters a client snapshot with a translated document without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Client},LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Filters a client snapshot with a cancellable translated document without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Client},System.Linq.Expressions.Expression{System.Func{LibTmux.Client,System.Boolean}})` | Filters a client snapshot without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Pane},LibTmux.Query.QueryDocument)` | Filters a pane snapshot with a translated document without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Pane},LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Filters a pane snapshot with a cancellable translated document without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Pane},System.Linq.Expressions.Expression{System.Func{LibTmux.Pane,System.Boolean}})` | Filters a pane snapshot without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Session},LibTmux.Query.QueryDocument)` | Filters a session snapshot with a translated document without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Session},LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Filters a session snapshot with a cancellable translated document without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Session},System.Linq.Expressions.Expression{System.Func{LibTmux.Session,System.Boolean}})` | Filters a session snapshot without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Window},LibTmux.Query.QueryDocument)` | Filters a window snapshot with a translated document without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Window},LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Filters a window snapshot with a cancellable translated document without reflection. |
| `LibTmux.Query.QueryExtensions.Matching(System.Collections.Generic.IEnumerable{LibTmux.Window},System.Linq.Expressions.Expression{System.Func{LibTmux.Window,System.Boolean}})` | Filters a window snapshot without reflection. |
| ```LibTmux.Query.QueryExtensions.Matching``1(System.Collections.Generic.IEnumerable{``0},LibTmux.Query.QueryDocument)``` | Filters a snapshot with an already translated document. |
| ```LibTmux.Query.QueryExtensions.Matching``1(System.Collections.Generic.IEnumerable{``0},LibTmux.Query.QueryDocument,System.Threading.CancellationToken)``` | Filters a snapshot with a cancellable translated document. |
| ```LibTmux.Query.QueryExtensions.Matching``1(System.Collections.Generic.IEnumerable{``0},System.Linq.Expressions.Expression{System.Func{``0,System.Boolean}})``` | Filters a snapshot with a declarative predicate. |
| ```LibTmux.Query.QueryExtensions.Plan``1(LibTmux.Query.QueryDocument,LibTmux.TmuxVersion,LibTmux.Query.QueryPushdown)``` | Plans an explicit query against the supplied daemon version without I/O. |
| ```LibTmux.Query.QueryExtensions.Translate``1(System.Linq.Expressions.Expression{System.Func{``0,System.Boolean}})``` | Translates an expression into a wire document. |
| `LibTmux.Query.QueryFieldCatalog.GetFields(LibTmux.Query.QueryTarget)` | Reads the supported fields for one portable query target. |
| ``LibTmux.Query.QueryPlan`1.ExecuteAsync(LibTmux.Server,System.Threading.CancellationToken)`` | Acquires a fresh snapshot and evaluates this plan. |
| ``LibTmux.Query.QueryResult`1.GetEnumerator`` | Inherits the base member contract. |
| `LibTmux.ResizePaneRequest.ToCommand(LibTmux.Pane)` | Returns a pane-resize request as one tmux command. |
| `LibTmux.ResizeWindowRequest.ToCommand(LibTmux.Window)` | Returns a window-resize request as one tmux command. |
| `LibTmux.RespawnRequest.ToCommand(LibTmux.Pane)` | Returns a respawn request as one tmux command for a pane. |
| `LibTmux.RunShellRequest.#ctor(System.String)` | Initializes a shell command. |
| `LibTmux.RunShellRequest.ToCommand(LibTmux.Server)` | Returns a shell request as one tmux command. |
| `LibTmux.SelectLayoutRequest.ToCommand(LibTmux.Window)` | Returns a layout request as one tmux command for a window. |
| `LibTmux.SelectPaneRequest.ToCommand(LibTmux.Pane)` | Returns a pane-selection request as one tmux command. |
| `LibTmux.SendKeysRequest.ToCommand(LibTmux.Pane)` | Returns a key request that needs only one tmux command. |
| `LibTmux.SendKeysRequest.ToCommands(LibTmux.Pane)` | Returns every command the key request sends, in order. |
| `LibTmux.Server.AttachSessionAsync(LibTmux.AttachSessionRequest,System.Threading.CancellationToken)` | Attaches a client to a session on this server. |
| `LibTmux.Server.BuildGuardedCommandLine(LibTmux.ServerGeneration,System.String,System.Collections.Generic.IReadOnlyList{System.String}[])` | Builds the argument vector for a raw tmux invocation that only takes effect while the named server generation is still current. |
| `LibTmux.Server.CaptureSnapshotAsync(LibTmux.SnapshotDepth,System.Threading.CancellationToken)` | Reads the server and answers a handle carrying what it found. |
| `LibTmux.Server.Chain` | Begins a chain that runs its commands in one tmux invocation. |
| `LibTmux.Server.ClearPromptHistoryAsync(System.Nullable{LibTmux.PromptType},System.Threading.CancellationToken)` | Forgets what has been typed at command prompts. |
| `LibTmux.Server.ConfigureAccessAsync(LibTmux.ServerAccessRequest,System.Threading.CancellationToken)` | Grants or withdraws another user's access to this server. |
| `LibTmux.Server.ConfirmBeforeAsync(LibTmux.ConfirmBeforeRequest,System.Threading.CancellationToken)` | Asks a client to confirm before running a command. |
| `LibTmux.Server.ConnectAsync(LibTmux.ServerConnectionOptions,System.Threading.CancellationToken)` | Connects to a configured tmux endpoint. |
| `LibTmux.Server.ConnectAsync(System.Threading.CancellationToken)` | Materializes this connection and returns its immutable replacement. |
| `LibTmux.Server.CreateOwnedAsync(LibTmux.ServerConnectionOptions,System.Threading.CancellationToken)` | Starts a server and takes ownership of it. |
| `LibTmux.Server.CreateOwnedSessionAsync(LibTmux.NewSessionRequest,System.Threading.CancellationToken)` | Creates a session and takes ownership of it. |
| `LibTmux.Server.CreateSessionAsync(LibTmux.NewSessionRequest,System.Threading.CancellationToken)` | Creates a session. |
| `LibTmux.Server.CreateSessionAsync(System.String,System.Threading.CancellationToken)` | Creates a detached session with the given name. |
| `LibTmux.Server.CreateSessionWithReceiptAsync(LibTmux.NewSessionRequest,System.Threading.CancellationToken)` | Creates a session and returns its initial window and pane identities. |
| `LibTmux.Server.DetachAllClientsAsync(System.String,System.String,System.Threading.CancellationToken)` | Detaches every client except one. |
| `LibTmux.Server.DetachClientAsync(System.String,System.String,System.Threading.CancellationToken)` | Detaches one client. |
| `LibTmux.Server.DisplayMessageAsync(LibTmux.DisplayMessageRequest,System.Threading.CancellationToken)` | Shows a message on a client. |
| `LibTmux.Server.EnterControlModeAsync(System.String,System.Threading.CancellationToken)` | Starts a tmux control client and keeps it running. |
| `LibTmux.Server.Equals(LibTmux.Server)` | Inherits the base member contract. |
| `LibTmux.Server.Equals(System.Object)` | Inherits the base member contract. |
| `LibTmux.Server.ExecuteCommandAsync(System.Collections.Generic.IReadOnlyList{System.String},System.Threading.CancellationToken)` | Executes one raw tmux command. |
| `LibTmux.Server.FindPaneAsync(LibTmux.PaneId,System.Threading.CancellationToken)` | Reads one pane by identifier, returning null when it is absent. |
| `LibTmux.Server.FindSessionAsync(LibTmux.SessionId,System.Threading.CancellationToken)` | Reads one session by identifier, returning null when it is absent. |
| `LibTmux.Server.FindSessionAsync(System.String,System.Threading.CancellationToken)` | Reads one session by exact name, returning null when it is absent. |
| `LibTmux.Server.FindWindowAsync(LibTmux.WindowId,System.Threading.CancellationToken)` | Reads one window by identifier, returning null when it is absent. |
| `LibTmux.Server.FromEnvironment(System.Collections.Generic.IReadOnlyDictionary{System.String,System.String})` | Returns the server whose pane this process was spawned in. |
| `LibTmux.Server.GetAttachedSessionsAsync(System.Threading.CancellationToken)` | Reads every session with at least one attached client. |
| `LibTmux.Server.GetClientsAsync(System.Threading.CancellationToken)` | Reads the clients attached to this server. |
| `LibTmux.Server.GetCommandsAsync(System.String,System.Threading.CancellationToken)` | Reads the commands this tmux knows. |
| `LibTmux.Server.GetHashCode` | Inherits the base member contract. |
| `LibTmux.Server.GetMessagesAsync(System.String,LibTmux.ShowMessagesMode,System.Threading.CancellationToken)` | Reads what the server has been logging. |
| `LibTmux.Server.GetPaneAsync(LibTmux.PaneId,System.Threading.CancellationToken)` | Reads one pane by identifier, throwing when it is absent. |
| `LibTmux.Server.GetPanesAsync(System.Threading.CancellationToken)` | Reads every pane on this server. |
| `LibTmux.Server.GetPromptHistoryAsync(System.Nullable{LibTmux.PromptType},System.Threading.CancellationToken)` | Reads what has been typed at command prompts. |
| `LibTmux.Server.GetSessionAsync(LibTmux.SessionId,System.Threading.CancellationToken)` | Reads one session by identifier, throwing when it is absent. |
| `LibTmux.Server.GetSessionAsync(System.String,System.Threading.CancellationToken)` | Reads one session by exact name, throwing when it is absent. |
| `LibTmux.Server.GetSessionsAsync(System.Threading.CancellationToken)` | Reads every session on this server. |
| `LibTmux.Server.GetWindowAsync(LibTmux.WindowId,System.Threading.CancellationToken)` | Reads one window by identifier, throwing when it is absent. |
| `LibTmux.Server.GetWindowsAsync(System.Threading.CancellationToken)` | Reads every window on this server. |
| `LibTmux.Server.HasSessionAsync(System.String,System.Boolean,System.Threading.CancellationToken)` | Reports whether a session exists. |
| `LibTmux.Server.IfShellAsync(LibTmux.IfShellRequest,System.Threading.CancellationToken)` | Runs one tmux command or another depending on a shell command. |
| `LibTmux.Server.InspectAsync(System.Threading.CancellationToken)` | Reads the live endpoint identity without running its initializer. |
| `LibTmux.Server.IsAliveAsync(System.Threading.CancellationToken)` | Reports whether a tmux server is answering. |
| `LibTmux.Server.IsValidLayoutCandidate(System.String,System.Int32)` | Checks a layout's syntax without contacting a server. |
| `LibTmux.Server.KillAsync(System.Threading.CancellationToken)` | Stops the tmux server. |
| `LibTmux.Server.KillSessionAsync(System.String,System.Threading.CancellationToken)` | Stops one session. |
| `LibTmux.Server.LockAsync(System.Threading.CancellationToken)` | Locks every client attached to this server. |
| `LibTmux.Server.LockClientAsync(System.String,System.Threading.CancellationToken)` | Locks one client. |
| `LibTmux.Server.Open(LibTmux.ServerConnectionOptions)` | Opens an unmaterialized server connection handle. |
| `LibTmux.Server.OpenWaitChannel(System.String)` | Opens a wait on a channel that survives a timed attempt. |
| `LibTmux.Server.QueryClientsAsync(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Queries live attached clients using a portable query document narrowed by tmux 3.4+ when possible. |
| `LibTmux.Server.QueryClientsAsync(System.Linq.Expressions.Expression{System.Func{LibTmux.Client,System.Boolean}},System.Threading.CancellationToken)` | Queries live attached clients using a portable predicate narrowed by tmux 3.4+ when possible. |
| `LibTmux.Server.QueryPanesAsync(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Queries live panes across all sessions using a portable query document narrowed by tmux when possible. |
| `LibTmux.Server.QueryPanesAsync(System.Linq.Expressions.Expression{System.Func{LibTmux.Pane,System.Boolean}},System.Threading.CancellationToken)` | Queries live panes across all sessions using a portable predicate narrowed by tmux when possible. |
| `LibTmux.Server.QuerySessionsAsync(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Queries live sessions using a portable query document narrowed by tmux when possible. |
| `LibTmux.Server.QuerySessionsAsync(System.Linq.Expressions.Expression{System.Func{LibTmux.Session,System.Boolean}},System.Threading.CancellationToken)` | Queries live sessions using a portable predicate narrowed by tmux when possible. |
| `LibTmux.Server.QueryWindowsAsync(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Queries live windows across all sessions using a portable query document narrowed by tmux when possible. |
| `LibTmux.Server.QueryWindowsAsync(System.Linq.Expressions.Expression{System.Func{LibTmux.Window,System.Boolean}},System.Threading.CancellationToken)` | Queries live windows across all sessions using a portable predicate narrowed by tmux when possible. |
| `LibTmux.Server.RefreshClientAsync(System.String,System.Boolean,System.Threading.CancellationToken)` | Redraws one client. |
| `LibTmux.Server.RunShellAsync(LibTmux.RunShellRequest,System.Threading.CancellationToken)` | Runs a shell command and reports what it printed. |
| `LibTmux.Server.SearchClientsAsync(LibTmux.UnsafeTmuxFilter,System.Threading.CancellationToken)` | Runs a tmux-side filter over every attached client. |
| `LibTmux.Server.SearchPanesAsync(LibTmux.UnsafeTmuxFilter,System.Threading.CancellationToken)` | Runs a tmux-side filter over every pane. |
| `LibTmux.Server.SearchSessionsAsync(LibTmux.UnsafeTmuxFilter,System.Threading.CancellationToken)` | Runs a tmux-side filter over every session. |
| `LibTmux.Server.SearchWindowsAsync(LibTmux.UnsafeTmuxFilter,System.Threading.CancellationToken)` | Runs a tmux-side filter over every window. |
| `LibTmux.Server.ShowCommandPromptAsync(LibTmux.CommandPromptRequest,System.Threading.CancellationToken)` | Asks a client for input and runs a command with the answer. |
| `LibTmux.Server.ShowMenuAsync(LibTmux.DisplayMenuRequest,System.Threading.CancellationToken)` | Shows a menu on a client. |
| `LibTmux.Server.SourceFileAsync(System.String,System.Boolean,System.Boolean,System.Boolean,System.Threading.CancellationToken)` | Reads a tmux configuration file. |
| `LibTmux.Server.StartServerAsync(System.Threading.CancellationToken)` | Starts the tmux server without creating a session. |
| `LibTmux.Server.SuspendClientAsync(System.String,System.Threading.CancellationToken)` | Suspends one client. |
| `LibTmux.Server.SwitchClientAsync(System.String,System.Threading.CancellationToken)` | Switches the caller's client to another session. |
| `LibTmux.Server.ThrowIfDeadAsync(System.Threading.CancellationToken)` | Throws unless a tmux server is answering. |
| `LibTmux.Server.ValidateLayoutsAsync(System.Collections.Generic.IEnumerable{System.ValueTuple{System.String,System.Int32}},System.Threading.CancellationToken)` | Checks layouts before a workspace changes the server. |
| `LibTmux.Server.WaitForAsync(LibTmux.WaitForRequest,System.Threading.CancellationToken)` | Waits on, signals, locks, or unlocks a tmux channel. |
| `LibTmux.Server.Within(System.TimeSpan)` | Returns this server with every command bounded by a timeout of the caller's choosing. |
| `LibTmux.Server.op_Equality(LibTmux.Server,LibTmux.Server)` | Reports whether two handles reach the same server endpoint. |
| `LibTmux.Server.op_Inequality(LibTmux.Server,LibTmux.Server)` | Reports whether two handles reach different server endpoints. |
| `LibTmux.ServerAccessRequest.ToCommand(LibTmux.Server)` | Returns an access request as one tmux command. |
| `LibTmux.ServerGeneration.#ctor(System.Int32,System.Int64)` | Initializes a server generation. |
| `LibTmux.ServerGeneration.Parse(System.String)` | Parses a generation reported in . |
| `LibTmux.ServerMirror.DisposeAsync` | Stops listening and detaches the control client; the last view stays readable. |
| `LibTmux.ServerMirror.OpenAsync(LibTmux.Session,System.TimeSpan,System.Threading.CancellationToken)` | Mirrors the server an anchor session belongs to. |
| `LibTmux.ServerMirror.WaitForNewerAsync(System.Int64,System.Threading.CancellationToken)` | Waits for a view newer than an epoch. |
| `LibTmux.ServerMirror.WaitUntilAsync(System.Func{LibTmux.ServerMirrorView,System.Boolean},System.TimeSpan,System.Threading.CancellationToken)` | Waits until a view satisfies a condition, testing the current view first. |
| `LibTmux.ServerMirror.WatchAsync(System.Threading.CancellationToken)` | Streams the current view and then each newer one, skipping any published while the reader was busy. |
| `LibTmux.ServerMirrorView.#ctor(System.Int64,LibTmux.Server,System.Collections.Generic.IReadOnlyList{LibTmux.Client})` | One state of a mirrored server. |
| `LibTmux.Session.AttachAsync(LibTmux.AttachSessionRequest,System.Threading.CancellationToken)` | Attaches a client to this session. |
| `LibTmux.Session.CreateOwnedWindowAsync(LibTmux.NewWindowRequest,System.Threading.CancellationToken)` | Creates a window in this session and takes ownership of it. |
| `LibTmux.Session.CreateWindowAsync(LibTmux.NewWindowRequest,System.Threading.CancellationToken)` | Creates a window in this session. |
| `LibTmux.Session.CreateWindowAsync(System.String,System.Threading.CancellationToken)` | Creates a detached window in this session with the given name. |
| `LibTmux.Session.CreateWindowWithReceiptAsync(LibTmux.NewWindowRequest,System.Threading.CancellationToken)` | Creates a window and returns its initial pane identity. |
| `LibTmux.Session.DetachClientAsync(System.String,System.Threading.CancellationToken)` | Detaches every client attached to this session. |
| `LibTmux.Session.Equals(LibTmux.Session)` | Inherits the base member contract. |
| `LibTmux.Session.Equals(System.Object)` | Inherits the base member contract. |
| `LibTmux.Session.ExecuteCommandAsync(System.Collections.Generic.IReadOnlyList{System.String},System.String,System.Threading.CancellationToken)` | Executes one raw tmux command against this session. |
| `LibTmux.Session.FindWindowAsync(LibTmux.WindowId,System.Threading.CancellationToken)` | Reads one of this session's windows by identifier. |
| `LibTmux.Session.FindWindowAsync(System.String,System.Threading.CancellationToken)` | Reads one of this session's windows by target. |
| `LibTmux.Session.FromEnvironmentAsync(System.Collections.Generic.IReadOnlyDictionary{System.String,System.String},System.Threading.CancellationToken)` | Returns the session holding the pane this process runs in. |
| `LibTmux.Session.GetActivePaneAsync(System.Threading.CancellationToken)` | Reads from tmux the pane this session shows: its current window's active pane. |
| `LibTmux.Session.GetHashCode` | Inherits the base member contract. |
| `LibTmux.Session.GetPanesAsync(System.Threading.CancellationToken)` | Reads this session's panes from tmux. |
| `LibTmux.Session.GetWindowAsync(LibTmux.WindowId,System.Threading.CancellationToken)` | Reads one window in this session, throwing when it is absent. |
| `LibTmux.Session.GetWindowAsync(System.String,System.Threading.CancellationToken)` | Reads one window in this session, throwing when it is absent. |
| `LibTmux.Session.GetWindowsAsync(System.Threading.CancellationToken)` | Reads this session's windows from tmux. |
| `LibTmux.Session.HoldWaitClientAsync(System.Threading.CancellationToken)` | Keeps the control client that waits on this session's panes use attached until the handle is disposed. |
| `LibTmux.Session.KillAsync(System.Boolean,System.Boolean,System.Boolean,System.Threading.CancellationToken)` | Stops this session. |
| `LibTmux.Session.KillWindowAsync(System.String,System.Threading.CancellationToken)` | Stops one window in this session. |
| `LibTmux.Session.LockAsync(System.Threading.CancellationToken)` | Locks this session. |
| `LibTmux.Session.QueryPanesAsync(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Queries this session's panes using a portable query document narrowed by tmux when possible. |
| `LibTmux.Session.QueryPanesAsync(System.Linq.Expressions.Expression{System.Func{LibTmux.Pane,System.Boolean}},System.Threading.CancellationToken)` | Queries this session's panes using a portable predicate narrowed by tmux when possible. |
| `LibTmux.Session.QueryWindowsAsync(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Queries this session's windows using a portable query document narrowed by tmux when possible. |
| `LibTmux.Session.QueryWindowsAsync(System.Linq.Expressions.Expression{System.Func{LibTmux.Window,System.Boolean}},System.Threading.CancellationToken)` | Queries this session's windows using a portable predicate narrowed by tmux when possible. |
| `LibTmux.Session.RefreshAsync(System.Threading.CancellationToken)` | Re-reads this session from tmux. |
| `LibTmux.Session.RenameAsync(System.String,System.Threading.CancellationToken)` | Renames this session. |
| `LibTmux.Session.SearchPanesAsync(LibTmux.UnsafeTmuxFilter,System.Threading.CancellationToken)` | Runs a tmux-side filter over this session's panes. |
| `LibTmux.Session.SearchWindowsAsync(LibTmux.UnsafeTmuxFilter,System.Threading.CancellationToken)` | Runs a tmux-side filter over this session's windows. |
| `LibTmux.Session.SelectLastWindowAsync(System.Threading.CancellationToken)` | Selects the window that was last active. |
| `LibTmux.Session.SelectNextWindowAsync(System.Threading.CancellationToken)` | Selects the next window. |
| `LibTmux.Session.SelectPreviousWindowAsync(System.Threading.CancellationToken)` | Selects the previous window. |
| `LibTmux.Session.SelectWindowAsync(System.String,System.Threading.CancellationToken)` | Selects a window in this session. |
| `LibTmux.Session.SwitchClientAsync(System.Threading.CancellationToken)` | Switches the current client to this session. |
| `LibTmux.Session.op_Equality(LibTmux.Session,LibTmux.Session)` | Reports whether two handles name the same session. |
| `LibTmux.Session.op_Inequality(LibTmux.Session,LibTmux.Session)` | Reports whether two handles name different sessions. |
| `LibTmux.SessionId.#ctor(System.Int32)` | Initializes a session identifier. |
| `LibTmux.SessionId.CompareTo(LibTmux.SessionId)` | Orders this identifier against another numerically. |
| `LibTmux.SessionId.Parse(System.ReadOnlySpan{System.Char})` | Parses a prefixed session identifier from a span. |
| `LibTmux.SessionId.Parse(System.String)` | Parses a prefixed session identifier. |
| `LibTmux.SessionId.ToString` | Returns the canonical prefixed identifier. |
| `LibTmux.SessionId.TryParse(System.ReadOnlySpan{System.Char},LibTmux.SessionId@)` | Tries to parse a prefixed session identifier from a span. |
| `LibTmux.SessionId.TryParse(System.String,LibTmux.SessionId@)` | Tries to parse a prefixed session identifier. |
| `LibTmux.SessionId.op_GreaterThan(LibTmux.SessionId,LibTmux.SessionId)` | Reports whether one identifier was handed out after another. |
| `LibTmux.SessionId.op_GreaterThanOrEqual(LibTmux.SessionId,LibTmux.SessionId)` | Reports whether one identifier was handed out no earlier than another. |
| `LibTmux.SessionId.op_LessThan(LibTmux.SessionId,LibTmux.SessionId)` | Reports whether one identifier was handed out before another. |
| `LibTmux.SessionId.op_LessThanOrEqual(LibTmux.SessionId,LibTmux.SessionId)` | Reports whether one identifier was handed out no later than another. |
| `LibTmux.SetHookRequest.#ctor(System.String,System.String)` | Initializes a request to set one hook. |
| `LibTmux.SetHookRequest.ToCommand(LibTmux.TmuxHooks)` | Returns a hook request as one tmux command. |
| `LibTmux.SetHooksRequest.#ctor(System.String,System.Collections.Generic.IReadOnlyDictionary{System.Int32,System.String})` | Initializes a request to set several entries of one hook. |
| `LibTmux.SetOptionRequest.#ctor(System.String,System.String)` | Initializes a request to set one option. |
| `LibTmux.SetOptionRequest.ToCommand(LibTmux.TmuxOptions)` | Returns an option request as one tmux command. |
| `LibTmux.SplitPaneRequest.ToCommand(LibTmux.Pane)` | Returns a split request as one tmux command. |
| `LibTmux.StaleServerGenerationException.#ctor(System.String,LibTmux.ServerGeneration,LibTmux.ServerGeneration,System.Exception)` | Initializes a stale-generation exception. |
| `LibTmux.StaleServerGenerationException.#ctor(System.String,LibTmux.ServerGeneration,System.Exception)` | Initializes a stale-generation exception when the replacement is unknown. |
| `LibTmux.SwapPaneRequest.ToCommand(LibTmux.Pane)` | Returns a pane-swap request as one tmux command. |
| `LibTmux.TmuxBuffer.#ctor(System.String,System.Int64,System.String)` | Initializes one buffer. |
| `LibTmux.TmuxBuffers.DeleteAsync(System.String,System.Threading.CancellationToken)` | Forgets a buffer. |
| `LibTmux.TmuxBuffers.GetAllAsync(System.Threading.CancellationToken)` | Reads every buffer. |
| `LibTmux.TmuxBuffers.GetAsync(System.String,System.Threading.CancellationToken)` | Reads a buffer in full. |
| `LibTmux.TmuxBuffers.GetLinesAsync(LibTmux.ListBuffersRequest,System.Threading.CancellationToken)` | Reads the buffers as tmux rendered them. |
| `LibTmux.TmuxBuffers.LoadAsync(System.String,System.String,System.Threading.CancellationToken)` | Puts a file's contents into a buffer. |
| `LibTmux.TmuxBuffers.SaveAsync(System.String,System.String,System.Boolean,System.Threading.CancellationToken)` | Writes a buffer to a file. |
| `LibTmux.TmuxBuffers.SetAsync(System.String,System.String,System.Boolean,System.Threading.CancellationToken)` | Puts text into a buffer. |
| `LibTmux.TmuxChain.ExecuteAsync(System.Threading.CancellationToken)` | Runs every command in one tmux invocation. |
| `LibTmux.TmuxChain.Then(LibTmux.TmuxCommand)` | Adds one command and returns the longer chain. |
| `LibTmux.TmuxChain.Then(System.Collections.Generic.IEnumerable{LibTmux.TmuxCommand})` | Adds every command in order and returns the longer chain. |
| `LibTmux.TmuxChain.Then(System.String,System.String[])` | Adds one command by name and returns the longer chain. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.HookRequest,LibTmux.TmuxHooks,LibTmux.Server,System.Threading.CancellationToken)` | Runs a hook on its own. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.ITmuxRequest{LibTmux.Pane},LibTmux.Pane,System.Threading.CancellationToken)` | Runs a pane request on its own. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.ITmuxRequest{LibTmux.Server},LibTmux.Server,System.Threading.CancellationToken)` | Runs a server request on its own. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.ITmuxRequest{LibTmux.Session},LibTmux.Session,System.Threading.CancellationToken)` | Runs a session request on its own. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.ITmuxRequest{LibTmux.TmuxHooks},LibTmux.TmuxHooks,LibTmux.Server,System.Threading.CancellationToken)` | Runs a hook request on its own. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.ITmuxRequest{LibTmux.TmuxOptions},LibTmux.TmuxOptions,LibTmux.Server,System.Threading.CancellationToken)` | Runs an option request on its own. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.ITmuxRequest{LibTmux.Window},LibTmux.Window,System.Threading.CancellationToken)` | Runs a window request on its own. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.SendKeysRequest,LibTmux.Pane,LibTmux.IControlModeSession,System.Threading.CancellationToken)` | Runs a key request through a control client. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.SendKeysRequest,LibTmux.Pane,System.Threading.CancellationToken)` | Runs the text and optional Enter commands of a key request. |
| `LibTmux.TmuxChaining.ExecuteAsync(LibTmux.SetHooksRequest,LibTmux.TmuxHooks,LibTmux.Server,System.Threading.CancellationToken)` | Runs a multi-entry hook request in one invocation. |
| `LibTmux.TmuxChaining.ToCommands(LibTmux.SetHooksRequest,LibTmux.TmuxHooks)` | Returns every command a multi-entry hook request sends. |
| `LibTmux.TmuxChaining.ToRunCommand(LibTmux.HookRequest,LibTmux.TmuxHooks)` | Returns running a hook as one tmux command. |
| `LibTmux.TmuxChaining.ToUnsetCommand(LibTmux.HookRequest,LibTmux.TmuxHooks)` | Returns removing a hook as one tmux command. |
| `LibTmux.TmuxCleanupException.#ctor(System.String,System.OperationCanceledException,System.Int32,System.Exception)` | Initializes a cleanup exception. |
| `LibTmux.TmuxClientDetachedNotification.#ctor(System.String)` | A client detached (%client-detached). |
| `LibTmux.TmuxClientSessionChangedNotification.#ctor(System.String,LibTmux.SessionId,System.String)` | Another client switched sessions (%client-session-changed). |
| `LibTmux.TmuxCommand.#ctor(System.String,System.Collections.Generic.IReadOnlyList{System.String})` | Initializes a tmux command. |
| `LibTmux.TmuxCommand.Create(System.String,System.String[])` | Creates a command from its name and arguments. |
| `LibTmux.TmuxCommand.Deconstruct(System.String@,System.Collections.Generic.IReadOnlyList{System.String}@)` | Deconstructs the command into its name and arguments. |
| `LibTmux.TmuxCommand.Equals(LibTmux.TmuxCommand)` | Inherits the base member contract. |
| `LibTmux.TmuxCommand.GetHashCode` | Inherits the base member contract. |
| `LibTmux.TmuxCommand.ToArguments` | Returns this command the way tmux receives it. |
| `LibTmux.TmuxCommandException.#ctor(System.String,LibTmux.TmuxCommandResult,System.Exception)` | Initializes a command exception. |
| `LibTmux.TmuxCommandNotFoundException.#ctor(System.String,System.String,System.Exception)` | Initializes a command-not-found exception. |
| `LibTmux.TmuxCommandResult.#ctor(System.Collections.Generic.IReadOnlyList{System.String},System.Int32,System.ReadOnlyMemory{System.Byte},System.ReadOnlyMemory{System.Byte},System.Collections.Generic.IReadOnlyList{System.String},System.Collections.Generic.IReadOnlyList{System.String})` | Initializes a command result. |
| `LibTmux.TmuxCommandResult.Equals(LibTmux.TmuxCommandResult)` | Inherits the base member contract. |
| `LibTmux.TmuxCommandResult.GetHashCode` | Inherits the base member contract. |
| `LibTmux.TmuxEnvironment.GetAllAsync(System.Threading.CancellationToken)` | Reads every variable in this environment. |
| `LibTmux.TmuxEnvironment.GetAsync(System.String,System.Threading.CancellationToken)` | Reads one variable. |
| `LibTmux.TmuxEnvironment.RemoveAsync(System.String,System.Threading.CancellationToken)` | Marks a variable removed for the panes tmux spawns. |
| `LibTmux.TmuxEnvironment.SetAsync(System.String,System.String,System.Boolean,System.Boolean,System.Threading.CancellationToken)` | Sets one variable. |
| `LibTmux.TmuxEnvironment.UnsetAsync(System.String,System.Threading.CancellationToken)` | Forgets a variable entirely. |
| `LibTmux.TmuxEnvironmentEntry.#ctor(System.String,System.String,System.Boolean)` | Initializes one environment variable. |
| `LibTmux.TmuxEventsDroppedEvent.#ctor(System.Int64,System.Int64)` | Reports notifications discarded because the bounded event buffer was full. |
| `LibTmux.TmuxExitEvent.#ctor(System.String)` | The control client ended. |
| `LibTmux.TmuxHook.#ctor(System.String,System.Collections.Generic.IReadOnlyList{LibTmux.TmuxHookEntry})` | Initializes one hook. |
| `LibTmux.TmuxHookEntry.#ctor(System.Int32,System.String)` | Initializes one hook entry. |
| `LibTmux.TmuxHooks.GetAllAsync(LibTmux.ListHooksRequest,System.Threading.CancellationToken)` | Reads every hook in the scope. |
| `LibTmux.TmuxHooks.GetAsync(LibTmux.HookRequest,System.Threading.CancellationToken)` | Reads one hook. |
| `LibTmux.TmuxHooks.GetAsync(System.String,System.Threading.CancellationToken)` | Reads one hook by name. |
| `LibTmux.TmuxHooks.RunAsync(LibTmux.HookRequest,System.Threading.CancellationToken)` | Runs a hook's commands now, without waiting for it to fire. |
| `LibTmux.TmuxHooks.RunAsync(System.String,System.Threading.CancellationToken)` | Runs a hook's commands now by name, without waiting for it to fire. |
| `LibTmux.TmuxHooks.SetAsync(LibTmux.SetHookRequest,System.Threading.CancellationToken)` | Sets one hook entry. |
| `LibTmux.TmuxHooks.SetAsync(LibTmux.SetHooksRequest,System.Threading.CancellationToken)` | Sets several entries of one hook. |
| `LibTmux.TmuxHooks.SetAsync(System.String,System.String,System.Threading.CancellationToken)` | Sets one hook entry by name. |
| `LibTmux.TmuxHooks.UnsetAsync(LibTmux.HookRequest,System.Threading.CancellationToken)` | Removes a hook. |
| `LibTmux.TmuxHooks.UnsetAsync(System.String,System.Threading.CancellationToken)` | Removes a hook by name. |
| `LibTmux.TmuxInvocation.#ctor(System.Collections.Generic.IReadOnlyList{System.String})` | Initializes an invocation. |
| `LibTmux.TmuxKeys.BindAsync(LibTmux.BindKeyRequest,System.Threading.CancellationToken)` | Binds a key to a tmux command. |
| `LibTmux.TmuxKeys.GetAllAsync(System.String,System.String,System.Threading.CancellationToken)` | Reads the bindings as tmux rendered them. |
| `LibTmux.TmuxKeys.UnbindAsync(LibTmux.UnbindKeyRequest,System.Threading.CancellationToken)` | Removes a binding, or every binding in a table. |
| `LibTmux.TmuxLayoutChangedNotification.#ctor(LibTmux.WindowId,System.String,System.String,System.String)` | A window's layout changed (%layout-change). |
| `LibTmux.TmuxMenuItem.#ctor(System.String,System.String,System.String)` | Initializes one menu item. |
| `LibTmux.TmuxNotificationEvent.#ctor(System.String,System.Collections.Generic.IReadOnlyList{System.String})` | A notification emitted by tmux outside pane output, pause, continue, and exit. |
| `LibTmux.TmuxNotificationEvent.TryParse(LibTmux.TmuxNotification@)` | Attempts to parse this notification into a typed record. |
| `LibTmux.TmuxObjectNotFoundException.#ctor(System.String,System.String,System.Exception)` | Initializes a missing-object exception. |
| `LibTmux.TmuxOperationCanceledException.#ctor(System.String,System.Threading.CancellationToken,System.Boolean,System.Int32,System.Exception)` | Initializes a tmux cancellation exception. |
| `LibTmux.TmuxOption.#ctor(System.String,LibTmux.TmuxOptionValue,System.Nullable{System.Int32},System.Boolean)` | Initializes an option. |
| `LibTmux.TmuxOptionException.#ctor(System.String,System.String,System.Exception)` | Initializes the exception for one rejected option. |
| `LibTmux.TmuxOptionKey.Flag(System.String)` | Declares an option tmux holds as a flag, which it reports as on or off. |
| `LibTmux.TmuxOptionKey.Number(System.String)` | Declares an option tmux holds as a whole number. |
| `LibTmux.TmuxOptionKey.Text(System.String)` | Declares an option read as the text tmux reports, which suits a string, a choice, a style or a colour. |
| ``LibTmux.TmuxOptionKey`1.ToString`` | Inherits the base member contract. |
| `LibTmux.TmuxOptionValue.#ctor(System.String,LibTmux.TmuxOptionState,System.Nullable{System.Boolean},System.Nullable{System.Int64})` | Initializes an option value. |
| `LibTmux.TmuxOptions.GetAllAsync(LibTmux.GetOptionsRequest,System.Threading.CancellationToken)` | Reads every option in the scope. |
| `LibTmux.TmuxOptions.GetAsync(LibTmux.GetOptionRequest,System.Threading.CancellationToken)` | Reads one option. |
| `LibTmux.TmuxOptions.GetAsync(System.String,System.Threading.CancellationToken)` | Reads one option from this scope, returning null when unset. |
| ```LibTmux.TmuxOptions.GetAsync``1(LibTmux.TmuxOptionKey{``0},System.Threading.CancellationToken)``` | Reads the value an option has in this scope, as its key's type. |
| `LibTmux.TmuxOptions.SetAsync(LibTmux.SetOptionRequest,System.Threading.CancellationToken)` | Sets one option. |
| `LibTmux.TmuxOptions.SetAsync(System.String,System.String,System.Threading.CancellationToken)` | Sets one option in this scope. |
| ```LibTmux.TmuxOptions.SetAsync``1(LibTmux.TmuxOptionKey{``0},``0,System.Threading.CancellationToken)``` | Sets an option in this scope from a value of its key's type. |
| `LibTmux.TmuxOptions.UnsetAsync(LibTmux.UnsetOptionRequest,System.Threading.CancellationToken)` | Unsets one option, returning it to what it inherits. |
| `LibTmux.TmuxOptions.UnsetAsync(System.String,System.Threading.CancellationToken)` | Unsets one option in this scope, returning it to what it inherits. |
| `LibTmux.TmuxOutputEvent.#ctor(LibTmux.PaneId,System.String)` | Bytes a pane wrote. |
| `LibTmux.TmuxPaneContinuedEvent.#ctor(LibTmux.PaneId)` | tmux resumed sending a pane's output to this client. |
| `LibTmux.TmuxPaneException.#ctor(System.String,LibTmux.PaneId,System.Exception)` | Initializes the exception for one pane. |
| `LibTmux.TmuxPaneGoneEvent.#ctor(LibTmux.PaneId)` | The pane a stream was watching left its window's arrangement. |
| `LibTmux.TmuxPaneModeChangedNotification.#ctor(LibTmux.PaneId)` | A pane entered or left a mode (%pane-mode-changed). |
| `LibTmux.TmuxPanePausedEvent.#ctor(LibTmux.PaneId)` | tmux stopped sending a pane's output to this client. |
| `LibTmux.TmuxPasteBufferChangedNotification.#ctor(System.String)` | A paste buffer changed (%paste-buffer-changed). |
| `LibTmux.TmuxPasteBufferDeletedNotification.#ctor(System.String)` | A paste buffer was deleted (%paste-buffer-deleted). |
| `LibTmux.TmuxProtocolException.#ctor(System.String,LibTmux.TmuxDispatchState,System.Exception)` | Initializes the exception for an unreadable answer. |
| `LibTmux.TmuxProtocolException.#ctor(System.String,System.String,LibTmux.TmuxDispatchState,System.Exception)` | Initializes the exception naming what tmux sent. |
| `LibTmux.TmuxSessionChangedNotification.#ctor(LibTmux.SessionId,System.String)` | The control client switched sessions (%session-changed). |
| `LibTmux.TmuxSessionExistsException.#ctor(System.String,System.String,System.Exception)` | Initializes the exception for one taken session name. |
| `LibTmux.TmuxSessionRenamedNotification.#ctor(LibTmux.SessionId,System.String)` | A session was renamed (%session-renamed). |
| `LibTmux.TmuxSessionWindowChangedNotification.#ctor(LibTmux.SessionId,LibTmux.WindowId)` | A session's active window changed (%session-window-changed). |
| `LibTmux.TmuxSessionsChangedNotification.#ctor` | The set of sessions changed (%sessions-changed). |
| `LibTmux.TmuxSize.Cells(System.Int32)` | Creates a size measured in terminal cells. |
| `LibTmux.TmuxSize.Parse(System.ReadOnlySpan{System.Char})` | Parses a positive cell count or percentage (1% to 100%) from a span. |
| `LibTmux.TmuxSize.Parse(System.String)` | Parses a positive cell count or percentage (1% to 100%). |
| `LibTmux.TmuxSize.Percent(System.Int32)` | Creates a size expressed as a percentage from 1 to 100. |
| `LibTmux.TmuxSize.ToString` | Formats this size for display or tmux arguments. |
| `LibTmux.TmuxSize.TryParse(System.ReadOnlySpan{System.Char},LibTmux.TmuxSize@)` | Tries to parse a positive cell count or percentage (1% to 100%) from a span. |
| `LibTmux.TmuxSize.TryParse(System.String,LibTmux.TmuxSize@)` | Tries to parse a positive cell count or percentage (1% to 100%). |
| `LibTmux.TmuxSubscriptionChangedNotification.#ctor(System.String,LibTmux.SessionId,System.Nullable{LibTmux.WindowId},System.Nullable{System.Int32},System.Nullable{LibTmux.PaneId},System.String)` | A control-mode format subscription changed (%subscription-changed). |
| `LibTmux.TmuxTransportException.#ctor(System.String,System.Collections.Generic.IReadOnlyList{System.String},LibTmux.TmuxDispatchState,System.Exception)` | Initializes a transport exception that knows whether tmux was started. |
| `LibTmux.TmuxTransportException.#ctor(System.String,System.Collections.Generic.IReadOnlyList{System.String},System.Exception)` | Initializes a transport exception whose dispatch state is unknown. |
| `LibTmux.TmuxUnsupportedOnReleaseException.#ctor(System.String,LibTmux.TmuxVersion,System.String,System.String,System.String,System.Exception)` | Initializes a release refusal. |
| `LibTmux.TmuxVersion.#ctor(System.String)` | Initializes a tmux version. |
| `LibTmux.TmuxVersion.CheckMinimumSupportedVersionAsync(System.Boolean,System.String,System.Threading.CancellationToken)` | Checks the package minimum and optionally throws. |
| `LibTmux.TmuxVersion.CompareTo(LibTmux.TmuxVersion)` | Compares parsed tmux versions. |
| `LibTmux.TmuxVersion.DetectAsync(System.String,System.Threading.CancellationToken)` | Detects the selected tmux executable version. |
| `LibTmux.TmuxVersion.DetectStringAsync(System.String,System.Threading.CancellationToken)` | Detects the selected tmux executable version string. |
| `LibTmux.TmuxVersion.EnsureAtLeast(LibTmux.TmuxVersion)` | Throws when this version is below a minimum. |
| `LibTmux.TmuxVersion.EnsureMinimumSupportedVersionAsync(System.String,System.Threading.CancellationToken)` | Throws when installed tmux is below the package minimum. |
| `LibTmux.TmuxVersion.IsAtLeast(LibTmux.TmuxVersion)` | Reports whether this version meets a minimum. |
| `LibTmux.TmuxVersion.IsInstalledAtLeastAsync(LibTmux.TmuxVersion,System.String,System.Threading.CancellationToken)` | Checks whether installed tmux meets a minimum. |
| `LibTmux.TmuxVersion.IsInstalledAtMostAsync(LibTmux.TmuxVersion,System.String,System.Threading.CancellationToken)` | Checks whether installed tmux is at most a maximum. |
| `LibTmux.TmuxVersion.IsInstalledNewerThanAsync(LibTmux.TmuxVersion,System.String,System.Threading.CancellationToken)` | Checks whether installed tmux is newer. |
| `LibTmux.TmuxVersion.IsInstalledOlderThanAsync(LibTmux.TmuxVersion,System.String,System.Threading.CancellationToken)` | Checks whether installed tmux is older. |
| `LibTmux.TmuxVersion.IsInstalledVersionAsync(LibTmux.TmuxVersion,System.String,System.Threading.CancellationToken)` | Checks exact installed version equality. |
| `LibTmux.TmuxVersion.IsMinimumSupportedVersionInstalledAsync(System.String,System.Threading.CancellationToken)` | Reports whether installed tmux meets the package minimum. |
| `LibTmux.TmuxVersion.Parse(System.String)` | Parses a tmux version string. |
| `LibTmux.TmuxVersion.ToString` | Inherits the base member contract. |
| `LibTmux.TmuxVersion.TryParse(System.String,LibTmux.TmuxVersion@)` | Tries to parse a tmux version string. |
| `LibTmux.TmuxVersion.op_GreaterThan(LibTmux.TmuxVersion,LibTmux.TmuxVersion)` | Reports whether the left version is newer. |
| `LibTmux.TmuxVersion.op_GreaterThanOrEqual(LibTmux.TmuxVersion,LibTmux.TmuxVersion)` | Reports whether the left version is at least the right version. |
| `LibTmux.TmuxVersion.op_LessThan(LibTmux.TmuxVersion,LibTmux.TmuxVersion)` | Reports whether the left version is older. |
| `LibTmux.TmuxVersion.op_LessThanOrEqual(LibTmux.TmuxVersion,LibTmux.TmuxVersion)` | Reports whether the left version is at most the right version. |
| `LibTmux.TmuxVersionTooLowException.#ctor(System.String,LibTmux.TmuxVersion,LibTmux.TmuxVersion,System.Exception)` | Initializes an unsupported-version exception. |
| `LibTmux.TmuxWait.UntilAsync(System.Func{System.Threading.CancellationToken,System.Threading.Tasks.Task{System.Boolean}},System.TimeSpan,System.TimeSpan,System.Boolean,System.Threading.CancellationToken)` | Waits until a probe reports the state was reached. |
| ```LibTmux.TmuxWait.UntilAsync``1(System.Func{System.Threading.CancellationToken,System.Threading.Tasks.Task{``0}},System.Func{``0,System.Boolean},System.TimeSpan,System.TimeSpan,System.Threading.CancellationToken)``` | Waits until a reading satisfies a predicate, and answers it. |
| `LibTmux.TmuxWaitChannel.CloseAsync(System.Threading.CancellationToken)` | Withdraws the waiter and ends its owned client lifetime. |
| `LibTmux.TmuxWaitChannel.DisposeAsync` | Withdraws the waiter from tmux. |
| `LibTmux.TmuxWaitChannel.WaitAsync(System.TimeSpan,System.Threading.CancellationToken)` | Waits for the signal, giving this attempt a budget. |
| `LibTmux.TmuxWaitTimeoutException.#ctor(System.String,System.TimeSpan,System.Exception)` | Initializes a wait-timeout exception. |
| `LibTmux.TmuxWindowAddedNotification.#ctor(LibTmux.WindowId,System.Boolean)` | A window was added (%window-add or %unlinked-window-add). |
| `LibTmux.TmuxWindowClosedNotification.#ctor(LibTmux.WindowId,System.Boolean)` | A window was closed (%window-close or %unlinked-window-close). |
| `LibTmux.TmuxWindowException.#ctor(System.String,LibTmux.WindowId,LibTmux.TmuxDispatchState,System.Exception)` | Initializes the exception for one window, stating whether tmux ran. |
| `LibTmux.TmuxWindowException.#ctor(System.String,LibTmux.WindowId,System.Exception)` | Initializes the exception for one window. |
| `LibTmux.TmuxWindowPaneChangedNotification.#ctor(LibTmux.WindowId,LibTmux.PaneId)` | A window's active pane changed (%window-pane-changed). |
| `LibTmux.TmuxWindowRenamedNotification.#ctor(LibTmux.WindowId,System.String,System.Boolean)` | A window was renamed (%window-renamed or %unlinked-window-renamed). |
| `LibTmux.UnbindKeyRequest.ToCommand` | Returns a key-unbinding request as one tmux command. |
| `LibTmux.UnsafeTmuxFilter.#ctor(System.String)` | A tmux filter expression passed through without translation. |
| `LibTmux.UnsetOptionRequest.#ctor(System.String)` | Initializes a request to unset one option. |
| `LibTmux.UnsetOptionRequest.ToCommand(LibTmux.TmuxOptions)` | Returns an unset request as one tmux command. |
| `LibTmux.UnsupportedQueryExpressionException.#ctor(System.String)` | Initializes the exception for one untranslatable expression. |
| `LibTmux.UnsupportedQueryExpressionException.#ctor(System.String,System.String,System.Exception)` | Initializes the exception naming the expression it refused. |
| `LibTmux.WaitForRequest.#ctor(System.String,LibTmux.TmuxWaitMode)` | Initializes a channel request. |
| `LibTmux.WaitForRequest.ToCommand` | Returns a channel request as one tmux command. |
| `LibTmux.Window.CreatePaneAsync(LibTmux.NewPaneRequest,System.Threading.CancellationToken)` | Creates a floating pane in this window. |
| `LibTmux.Window.CreateWindowAsync(LibTmux.NewWindowRequest,System.Threading.CancellationToken)` | Creates a window next to this one. |
| `LibTmux.Window.CreateWindowAsync(System.String,System.Threading.CancellationToken)` | Creates a window immediately after this one with the given name. |
| `LibTmux.Window.DisplayMessageAsync(LibTmux.DisplayMessageRequest,System.Threading.CancellationToken)` | Shows a message on the client viewing this window. |
| `LibTmux.Window.Equals(LibTmux.Window)` | Inherits the base member contract. |
| `LibTmux.Window.Equals(System.Object)` | Inherits the base member contract. |
| `LibTmux.Window.ExecuteCommandAsync(System.Collections.Generic.IReadOnlyList{System.String},System.String,System.Threading.CancellationToken)` | Executes one raw tmux command against this window. |
| `LibTmux.Window.FindPaneAsync(System.String,System.Threading.CancellationToken)` | Reads one pane in this window. |
| `LibTmux.Window.FromEnvironmentAsync(System.Collections.Generic.IReadOnlyDictionary{System.String,System.String},System.Threading.CancellationToken)` | Returns the window holding the pane this process runs in. |
| `LibTmux.Window.GetActivePaneAsync(System.Threading.CancellationToken)` | Reads from tmux this window's active pane. |
| `LibTmux.Window.GetHashCode` | Inherits the base member contract. |
| `LibTmux.Window.GetLinkedSessionsAsync(System.Threading.CancellationToken)` | Reads every session this window is linked into. |
| `LibTmux.Window.GetPaneAsync(System.String,System.Threading.CancellationToken)` | Reads one pane in this window, throwing when it is absent. |
| `LibTmux.Window.GetPanesAsync(System.Threading.CancellationToken)` | Reads this window's panes from tmux. |
| `LibTmux.Window.KillAsync(System.Boolean,System.Threading.CancellationToken)` | Stops this window. |
| `LibTmux.Window.LinkAsync(LibTmux.LinkWindowRequest,System.Threading.CancellationToken)` | Links this window into another session. |
| `LibTmux.Window.MoveAsync(LibTmux.MoveWindowRequest,System.Threading.CancellationToken)` | Moves this window to another index or session. |
| `LibTmux.Window.QueryPanesAsync(LibTmux.Query.QueryDocument,System.Threading.CancellationToken)` | Queries this window's panes using a portable query document narrowed by tmux when possible. |
| `LibTmux.Window.QueryPanesAsync(System.Linq.Expressions.Expression{System.Func{LibTmux.Pane,System.Boolean}},System.Threading.CancellationToken)` | Queries this window's panes using a portable predicate narrowed by tmux when possible. |
| `LibTmux.Window.RefreshAsync(System.Threading.CancellationToken)` | Re-reads this window from tmux. |
| `LibTmux.Window.RenameAsync(System.String,System.Threading.CancellationToken)` | Renames this window. |
| `LibTmux.Window.ResizeAsync(LibTmux.ResizeWindowRequest,System.Threading.CancellationToken)` | Resizes this window. |
| `LibTmux.Window.RespawnAsync(LibTmux.RespawnRequest,System.Threading.CancellationToken)` | Restarts the command running in this window. |
| `LibTmux.Window.RotateAsync(System.Nullable{LibTmux.WindowRotationDirection},System.Boolean,System.Threading.CancellationToken)` | Rotates the panes in this window. |
| `LibTmux.Window.SearchPanesAsync(LibTmux.UnsafeTmuxFilter,System.Threading.CancellationToken)` | Runs a tmux-side filter over this window's panes. |
| `LibTmux.Window.SelectAsync(System.Threading.CancellationToken)` | Selects this window in its session. |
| `LibTmux.Window.SelectLastPaneAsync(System.Nullable{LibTmux.PaneInputMode},System.Boolean,System.Threading.CancellationToken)` | Selects the pane that was last active. |
| `LibTmux.Window.SelectLayoutAsync(LibTmux.SelectLayoutRequest,System.Threading.CancellationToken)` | Applies a layout to this window. |
| `LibTmux.Window.SelectNextLayoutAsync(System.Threading.CancellationToken)` | Moves to the next layout. |
| `LibTmux.Window.SelectPaneAsync(System.String,System.Threading.CancellationToken)` | Selects a pane in this window. |
| `LibTmux.Window.SelectPreviousLayoutAsync(System.Threading.CancellationToken)` | Moves to the previous layout. |
| `LibTmux.Window.SplitPaneAsync(LibTmux.SplitPaneRequest,System.Threading.CancellationToken)` | Splits a pane in this window. |
| `LibTmux.Window.SwapAsync(LibTmux.WindowId,System.Boolean,System.Threading.CancellationToken)` | Swaps this window with another. |
| `LibTmux.Window.UnlinkAsync(System.Boolean,System.Collections.Generic.IReadOnlyList{LibTmux.PaneId},System.Threading.CancellationToken)` | Unlinks this placement only while its pane membership is unchanged. |
| `LibTmux.Window.UnlinkAsync(System.Boolean,System.Threading.CancellationToken)` | Removes this window's link to the session it was read through. |
| `LibTmux.Window.op_Equality(LibTmux.Window,LibTmux.Window)` | Reports whether two handles name the same window. |
| `LibTmux.Window.op_Inequality(LibTmux.Window,LibTmux.Window)` | Reports whether two handles name different windows. |
| `LibTmux.WindowEntityKey.#ctor(LibTmux.SessionId,LibTmux.WindowId,System.Int32)` | Identifies one window linked into one session. |
| `LibTmux.WindowEntityKey.ToString` | Inherits the base member contract. |
| `LibTmux.WindowId.#ctor(System.Int32)` | Initializes a window identifier. |
| `LibTmux.WindowId.CompareTo(LibTmux.WindowId)` | Orders this identifier against another numerically. |
| `LibTmux.WindowId.Parse(System.ReadOnlySpan{System.Char})` | Parses a prefixed window identifier from a span. |
| `LibTmux.WindowId.Parse(System.String)` | Parses a prefixed window identifier. |
| `LibTmux.WindowId.ToString` | Returns the canonical prefixed identifier. |
| `LibTmux.WindowId.TryParse(System.ReadOnlySpan{System.Char},LibTmux.WindowId@)` | Tries to parse a prefixed window identifier from a span. |
| `LibTmux.WindowId.TryParse(System.String,LibTmux.WindowId@)` | Tries to parse a prefixed window identifier. |
| `LibTmux.WindowId.op_GreaterThan(LibTmux.WindowId,LibTmux.WindowId)` | Reports whether one identifier was handed out after another. |
| `LibTmux.WindowId.op_GreaterThanOrEqual(LibTmux.WindowId,LibTmux.WindowId)` | Reports whether one identifier was handed out no earlier than another. |
| `LibTmux.WindowId.op_LessThan(LibTmux.WindowId,LibTmux.WindowId)` | Reports whether one identifier was handed out before another. |
| `LibTmux.WindowId.op_LessThanOrEqual(LibTmux.WindowId,LibTmux.WindowId)` | Reports whether one identifier was handed out no later than another. |

## Properties

| Member | Summary |
|---|---|
| `LibTmux.AttachSessionRequest.ClientFlags` | Gets the client flags sent with -f. |
| `LibTmux.AttachSessionRequest.DetachOthers` | Gets whether other clients are detached. |
| `LibTmux.AttachSessionRequest.ExitOnDetach` | Gets whether the client exits when the session is destroyed. |
| `LibTmux.AttachSessionRequest.ReadOnly` | Gets whether the client attaches read-only. |
| `LibTmux.AttachSessionRequest.Target` | Gets the session to attach, or null for the caller's own. |
| `LibTmux.BindKeyRequest.Command` | Gets the tmux command and its arguments. |
| `LibTmux.BindKeyRequest.Key` | Gets the key to bind. |
| `LibTmux.BindKeyRequest.KeyTable` | Gets the key table, or null for the prefix table. |
| `LibTmux.BindKeyRequest.Note` | Gets the note describing the binding. |
| `LibTmux.BindKeyRequest.Repeat` | Gets whether the key may repeat without the prefix. |
| `LibTmux.CapturePanePosition.BeginningOfHistory` | Gets the oldest line tmux still holds. |
| `LibTmux.CapturePanePosition.EndOfVisiblePane` | Gets the last line of the visible pane. |
| `LibTmux.CapturePanePosition.LineNumber` | Gets the line, or null for the extreme tmux writes as -. |
| `LibTmux.CapturePaneRequest.AlternateScreen` | Gets whether the alternate screen is captured. |
| `LibTmux.CapturePaneRequest.EndLine` | Gets the last line to capture. |
| `LibTmux.CapturePaneRequest.EscapeNonPrintable` | Gets whether unprintable bytes are escaped as octal. |
| `LibTmux.CapturePaneRequest.EscapeSequences` | Gets whether escape sequences are preserved. |
| `LibTmux.CapturePaneRequest.Hyperlinks` | Gets whether hyperlinks are captured. |
| `LibTmux.CapturePaneRequest.JoinWrappedLines` | Gets whether wrapped lines are joined. |
| `LibTmux.CapturePaneRequest.LineFlags` | Gets whether each line carries its flags. |
| `LibTmux.CapturePaneRequest.LineNumbers` | Gets whether each line carries its number. |
| `LibTmux.CapturePaneRequest.ModeScreen` | Gets whether the pane's mode screen is captured. |
| `LibTmux.CapturePaneRequest.Pending` | Gets whether pending output is captured. |
| `LibTmux.CapturePaneRequest.PreserveTrailingSpaces` | Gets whether trailing spaces are kept. |
| `LibTmux.CapturePaneRequest.Quiet` | Gets whether a missing alternate screen is not an error. |
| `LibTmux.CapturePaneRequest.StartLine` | Gets the first line to capture. |
| `LibTmux.CapturePaneRequest.TrimTrailingSpaces` | Gets whether trailing spaces are removed. |
| ``LibTmux.CapturedRelation`1.CapturedDepth`` | Gets the depth the owning snapshot reached. |
| ``LibTmux.CapturedRelation`1.Count`` | Inherits the base member contract. |
| ``LibTmux.CapturedRelation`1.IsCaptured`` | Gets whether the snapshot read this relation. |
| ``LibTmux.CapturedRelation`1.Item(System.Int32)`` | Inherits the base member contract. |
| ``LibTmux.CapturedRelation`1.Relation`` | Gets the relation name this instance carries. |
| ``LibTmux.CapturedValue`1.CapturedDepth`` | Gets the depth the owning snapshot reached. |
| ``LibTmux.CapturedValue`1.IsCaptured`` | Gets whether the snapshot read this relation. |
| ``LibTmux.CapturedValue`1.Relation`` | Gets the relation name this instance carries. |
| ``LibTmux.CapturedValue`1.Value`` | Gets the captured child. |
| `LibTmux.ChooseTreeRequest.Format` | Gets the format each row renders with. |
| `LibTmux.ChooseTreeRequest.NativeFilter` | Gets the raw tmux filter limiting the rows. |
| `LibTmux.ChooseTreeRequest.Reverse` | Gets whether the order is reversed. |
| `LibTmux.ChooseTreeRequest.SessionsCollapsed` | Gets whether sessions start collapsed. |
| `LibTmux.ChooseTreeRequest.Sort` | Gets how the rows are ordered. |
| `LibTmux.ChooseTreeRequest.WindowsCollapsed` | Gets whether windows start collapsed. |
| `LibTmux.ChooseTreeRequest.Zoom` | Gets whether the chooser pane is zoomed. |
| `LibTmux.Client.AttachedSessionId` | Gets the session the client was attached to when it was read. |
| `LibTmux.Client.Generation` | Gets the server generation captured with this client. |
| `LibTmux.Client.IsControlClient` | Gets whether the client speaks tmux's control protocol. |
| `LibTmux.Client.Name` | Gets the client name tmux knows it by. |
| `LibTmux.Client.RawFormatFields` | Gets the tmux fields captured when this handle materialized. |
| `LibTmux.Client.Server` | Gets the server that owns this client. |
| `LibTmux.Client.Tty` | Gets the terminal the client is on, when it has one. |
| `LibTmux.ClientAttachment.Pane` | The pane that window has active. |
| `LibTmux.ClientAttachment.Session` | The session the client is attached to. |
| `LibTmux.ClientAttachment.Window` | The window that session is showing. |
| `LibTmux.CommandPromptRequest.BackspaceExits` | Gets whether backspace on an empty prompt closes it. |
| `LibTmux.CommandPromptRequest.ExpandFormat` | Gets whether the template is expanded as a format. |
| `LibTmux.CommandPromptRequest.Inputs` | Gets the answer the prompt starts with. |
| `LibTmux.CommandPromptRequest.KeyOnly` | Gets whether the answer is the key itself rather than text. |
| `LibTmux.CommandPromptRequest.Literal` | Gets whether the answer is taken literally. |
| `LibTmux.CommandPromptRequest.NoFreeze` | Gets whether the client keeps redrawing while prompting. |
| `LibTmux.CommandPromptRequest.Numeric` | Gets whether only digits are accepted. |
| `LibTmux.CommandPromptRequest.OnInputChange` | Gets whether the command runs on every keystroke. |
| `LibTmux.CommandPromptRequest.OneKey` | Gets whether one keypress answers it. |
| `LibTmux.CommandPromptRequest.Prompt` | Gets the text shown to the person answering. |
| `LibTmux.CommandPromptRequest.TargetClient` | Gets the client to prompt, or null for the caller's own. |
| `LibTmux.CommandPromptRequest.Template` | Gets the command to run, with the answer substituted in. |
| `LibTmux.CommandPromptRequest.Type` | Gets what the prompt is asking for. |
| `LibTmux.ConfirmBeforeRequest.Command` | Gets the tmux command to run once confirmed. |
| `LibTmux.ConfirmBeforeRequest.ConfirmKey` | Gets the key that confirms, or null for tmux's default. |
| `LibTmux.ConfirmBeforeRequest.DefaultYes` | Gets whether pressing enter confirms rather than cancels. |
| `LibTmux.ConfirmBeforeRequest.Prompt` | Gets the question shown, or null for tmux's own wording. |
| `LibTmux.ConfirmBeforeRequest.TargetClient` | Gets the client to ask, or null for the caller's own. |
| `LibTmux.ControlModeCommandException.Command` | Gets the command tmux rejected. |
| `LibTmux.ControlModeCommandException.ErrorLines` | Gets the error lines tmux reported. |
| `LibTmux.ControlModeCommandException.OutputLines` | Gets output produced before tmux rejected the command. |
| `LibTmux.CopyModeRequest.Cancel` | Gets whether copy mode is left instead of entered. |
| `LibTmux.CopyModeRequest.ExitOnBottom` | Gets whether reaching the bottom leaves copy mode. |
| `LibTmux.CopyModeRequest.MouseDrag` | Gets whether the mode is entered for a mouse drag. |
| `LibTmux.CopyModeRequest.PageDown` | Gets whether the pane scrolls down one page on entry. |
| `LibTmux.CopyModeRequest.ScrollUp` | Gets whether the pane scrolls up one page on entry. |
| `LibTmux.CopyModeRequest.SourcePane` | Gets the pane whose content is shown instead. |
| `LibTmux.DisplayMenuRequest.BorderLines` | Gets which line style draws the border. |
| `LibTmux.DisplayMenuRequest.BorderStyle` | Gets the style of its border. |
| `LibTmux.DisplayMenuRequest.Items` | Gets the lines the menu offers. |
| `LibTmux.DisplayMenuRequest.Mouse` | Gets whether the mouse can choose an item. |
| `LibTmux.DisplayMenuRequest.SelectedStyle` | Gets the style of the selected line. |
| `LibTmux.DisplayMenuRequest.StartingChoice` | Gets the item selected when it opens. |
| `LibTmux.DisplayMenuRequest.StayOpen` | Gets whether the menu stays open after a choice. |
| `LibTmux.DisplayMenuRequest.Style` | Gets the style of the menu itself. |
| `LibTmux.DisplayMenuRequest.TargetClient` | Gets the client shown the menu. |
| `LibTmux.DisplayMenuRequest.TargetPane` | Gets the pane the menu belongs to. |
| `LibTmux.DisplayMenuRequest.Title` | Gets the title shown above them. |
| `LibTmux.DisplayMenuRequest.X` | Gets where the menu sits across the screen. |
| `LibTmux.DisplayMenuRequest.Y` | Gets where the menu sits down the screen. |
| `LibTmux.DisplayMessageRequest.AllFormats` | Gets whether every format variable is listed. |
| `LibTmux.DisplayMessageRequest.Delay` | Gets how long the message stays up. |
| `LibTmux.DisplayMessageRequest.Format` | Gets the format string used in place of the message. |
| `LibTmux.DisplayMessageRequest.Message` | Gets the message, which tmux expands as a format. |
| `LibTmux.DisplayMessageRequest.NoExpand` | Gets whether the message is sent without format expansion. |
| `LibTmux.DisplayMessageRequest.Notify` | Gets whether the message is delivered as a notification. |
| `LibTmux.DisplayMessageRequest.ReturnText` | Gets whether the message is printed rather than shown. |
| `LibTmux.DisplayMessageRequest.TargetClient` | Gets the client to show the message on. |
| `LibTmux.DisplayMessageRequest.UpdatePane` | Gets whether the pane is redrawn while the message is shown. |
| `LibTmux.DisplayMessageRequest.Verbose` | Gets whether format expansion is reported. |
| `LibTmux.DisplayPopupRequest.BorderLines` | Gets the border line style. |
| `LibTmux.DisplayPopupRequest.BorderStyle` | Gets the popup border style. |
| `LibTmux.DisplayPopupRequest.CloseExisting` | Gets whether an open popup is closed instead. |
| `LibTmux.DisplayPopupRequest.CloseMode` | Gets when the popup closes on its own. |
| `LibTmux.DisplayPopupRequest.CloseOnAnyKey` | Gets whether any key closes the popup. |
| `LibTmux.DisplayPopupRequest.Command` | Gets the command the popup runs. |
| `LibTmux.DisplayPopupRequest.Environment` | Gets the environment entries set on the command. |
| `LibTmux.DisplayPopupRequest.Height` | Gets the popup height in cells or as a percentage. |
| `LibTmux.DisplayPopupRequest.NoBorder` | Gets whether the popup has no border. |
| `LibTmux.DisplayPopupRequest.NoKeys` | Gets whether the popup ignores keys. |
| `LibTmux.DisplayPopupRequest.StartDirectory` | Gets the working directory for the command. |
| `LibTmux.DisplayPopupRequest.Style` | Gets the popup style. |
| `LibTmux.DisplayPopupRequest.TargetClient` | Gets the client to show the popup on. |
| `LibTmux.DisplayPopupRequest.Title` | Gets the popup title. |
| `LibTmux.DisplayPopupRequest.Width` | Gets the popup width in cells or as a percentage. |
| `LibTmux.DisplayPopupRequest.X` | Gets the column to place the popup at. |
| `LibTmux.DisplayPopupRequest.Y` | Gets the row to place the popup at. |
| `LibTmux.FindWindowRequest.IgnoreCase` | Gets whether the search ignores case. |
| `LibTmux.FindWindowRequest.MatchContent` | Gets whether pane content is searched. |
| `LibTmux.FindWindowRequest.MatchName` | Gets whether window names are searched. |
| `LibTmux.FindWindowRequest.MatchTitle` | Gets whether pane titles are searched. |
| `LibTmux.FindWindowRequest.Pattern` | Gets the text to look for. |
| `LibTmux.FindWindowRequest.Regex` | Gets whether the pattern is a regular expression. |
| `LibTmux.GetOptionRequest.Global` | Gets whether the global table is read instead of the local one. |
| `LibTmux.GetOptionRequest.IncludeHooks` | Gets whether hooks are listed alongside options. |
| `LibTmux.GetOptionRequest.IncludeInherited` | Gets whether values inherited from a parent scope are included. |
| `LibTmux.GetOptionRequest.Name` | Gets the option to read. |
| `LibTmux.GetOptionRequest.Quiet` | Gets whether a missing option is answered with nothing instead of an error. |
| `LibTmux.GetOptionRequest.Scope` | Gets the scope to read in, or null for the owner's own. |
| `LibTmux.GetOptionsRequest.Global` | Gets whether the global table is read instead of the local one. |
| `LibTmux.GetOptionsRequest.IncludeHooks` | Gets whether hooks are listed alongside options. |
| `LibTmux.GetOptionsRequest.IncludeInherited` | Gets whether values inherited from a parent scope are included. |
| `LibTmux.GetOptionsRequest.Quiet` | Gets whether an empty table is answered with nothing instead of an error. |
| `LibTmux.GetOptionsRequest.Scope` | Gets the scope to read in, or null for the owner's own. |
| `LibTmux.HookRequest.Global` | Gets whether the global table is used instead of the local one. |
| `LibTmux.HookRequest.Name` | Gets the hook name. |
| `LibTmux.HookRequest.Scope` | Gets the scope to reach it in, or null for the owner's own. |
| `LibTmux.IControlModeSession.Events` | Reads what tmux reports for as long as the client runs. |
| `LibTmux.IControlModeSession.IsRunning` | Gets whether the client is still running. |
| `LibTmux.IfShellRequest.Background` | Gets whether tmux runs the shell command without waiting. |
| `LibTmux.IfShellRequest.ElseCommand` | Gets the tmux command run when it fails, when any. |
| `LibTmux.IfShellRequest.ShellCommand` | Gets the shell command whose success decides. |
| `LibTmux.IfShellRequest.TargetPane` | Gets the pane the commands run against. |
| `LibTmux.IfShellRequest.ThenCommand` | Gets the tmux command run when it succeeds. |
| `LibTmux.IncompleteSnapshotException.CapturedDepth` | Gets the depth the snapshot actually reached. |
| `LibTmux.IncompleteSnapshotException.Relation` | Gets the relation the caller asked for. |
| `LibTmux.InconsistentSnapshotException.Generation` | Gets the daemon generation that answered the completed reads. |
| `LibTmux.InconsistentSnapshotException.RequestedDepth` | Gets the depth requested by the unsuccessful acquisition. |
| `LibTmux.LibTmuxException.Dispatch` | Gets whether the command reached tmux, and so whether a retry is safe. |
| `LibTmux.LibTmuxInfo.MaximumTestedTmuxVersion` | Gets the highest required tested tmux version. |
| `LibTmux.LibTmuxInfo.MinimumTmuxVersion` | Gets the minimum supported tmux version. |
| `LibTmux.LibTmuxInfo.Version` | Gets the library assembly version. |
| `LibTmux.LinkWindowRequest.Detach` | Gets whether the linked window is left unselected. |
| `LibTmux.LinkWindowRequest.Direction` | Gets whether to insert before or after the target. |
| `LibTmux.LinkWindowRequest.ReplaceExisting` | Gets whether a window already at the index is replaced. |
| `LibTmux.LinkWindowRequest.TargetIndex` | Gets the index to link at, or null for the next free one. |
| `LibTmux.LinkWindowRequest.TargetSession` | Gets the session the window is linked into. |
| `LibTmux.ListBuffersRequest.Filter` | Gets the tmux filter expression, kept as written. |
| `LibTmux.ListBuffersRequest.Format` | Gets the tmux format each buffer is rendered with. |
| `LibTmux.ListHooksRequest.Global` | Gets whether the global table is read instead of the local one. |
| `LibTmux.ListHooksRequest.Scope` | Gets the scope to read, or null for the owner's own. |
| `LibTmux.MovePaneRequest.Before` | Gets whether the pane lands before the target. |
| `LibTmux.MovePaneRequest.Detach` | Gets whether the moved pane is left unselected. |
| `LibTmux.MovePaneRequest.Direction` | Gets which side of the target the pane lands on. |
| `LibTmux.MovePaneRequest.FullWindow` | Gets whether the split spans the whole window. |
| `LibTmux.MovePaneRequest.Size` | Gets the size in cells or as a percentage. |
| `LibTmux.MovePaneRequest.Target` | Gets the pane or window to move against. |
| `LibTmux.MoveWindowRequest.Destination` | Gets the window part of the target, empty for the next free index. |
| `LibTmux.MoveWindowRequest.Direction` | Gets whether to insert before or after the destination. |
| `LibTmux.MoveWindowRequest.NoSelect` | Gets whether the moved window is left unselected. |
| `LibTmux.MoveWindowRequest.Renumber` | Gets whether the destination session's windows are renumbered. |
| `LibTmux.MoveWindowRequest.ReplaceExisting` | Gets whether a window already at the index is replaced. |
| `LibTmux.MoveWindowRequest.Session` | Gets the destination session, or null for the window's own. |
| `LibTmux.NewPaneRequest.ActiveBorderStyle` | Gets the border style while the pane is active. |
| `LibTmux.NewPaneRequest.Attach` | Gets whether the new pane becomes active. |
| `LibTmux.NewPaneRequest.Command` | Gets the command the new pane runs. |
| `LibTmux.NewPaneRequest.Empty` | Gets whether the pane starts with no command. |
| `LibTmux.NewPaneRequest.Environment` | Gets the environment entries set on the new pane. |
| `LibTmux.NewPaneRequest.Height` | Gets the pane height in cells. |
| `LibTmux.NewPaneRequest.InactiveBorderStyle` | Gets the border style while the pane is not active. |
| `LibTmux.NewPaneRequest.KeepOpen` | Gets whether the pane stays after its command exits. |
| `LibTmux.NewPaneRequest.Message` | Gets the message shown in the pane. |
| `LibTmux.NewPaneRequest.StartDirectory` | Gets the working directory for the new pane. |
| `LibTmux.NewPaneRequest.Style` | Gets the pane style. |
| `LibTmux.NewPaneRequest.Target` | Gets the window or pane to place against. |
| `LibTmux.NewPaneRequest.Width` | Gets the pane width in cells. |
| `LibTmux.NewPaneRequest.X` | Gets the column to place the pane at. |
| `LibTmux.NewPaneRequest.Y` | Gets the row to place the pane at. |
| `LibTmux.NewPaneRequest.Zoom` | Gets whether the new pane is zoomed. |
| `LibTmux.NewSessionRequest.Attach` | Gets whether the new session is attached rather than detached. |
| `LibTmux.NewSessionRequest.ClientFlags` | Gets the comma-separated client flags passed with -f. |
| `LibTmux.NewSessionRequest.Command` | Gets the command the first pane runs. |
| `LibTmux.NewSessionRequest.DetachOthers` | Gets whether other clients are detached on attach. |
| `LibTmux.NewSessionRequest.Environment` | Gets the environment entries set on the session. |
| `LibTmux.NewSessionRequest.ExpectedGeneration` | Gets the daemon generation required for creation, or null for endpoint-scoped creation. |
| `LibTmux.NewSessionRequest.Height` | Gets the requested height. |
| `LibTmux.NewSessionRequest.Name` | Gets the session name, or null to let tmux choose. |
| `LibTmux.NewSessionRequest.NoSize` | Gets whether tmux may ignore the requested size. |
| `LibTmux.NewSessionRequest.ReplaceExisting` | Gets whether a session of the same name is removed first. |
| `LibTmux.NewSessionRequest.StartDirectory` | Gets the working directory for the first pane. |
| `LibTmux.NewSessionRequest.Width` | Gets the requested width. |
| `LibTmux.NewSessionRequest.WindowName` | Gets the name of the first window. |
| `LibTmux.NewWindowRequest.Attach` | Gets whether the new window becomes current. |
| `LibTmux.NewWindowRequest.Command` | Gets the command the first pane runs. |
| `LibTmux.NewWindowRequest.Direction` | Gets whether to insert before or after the target. |
| `LibTmux.NewWindowRequest.Environment` | Gets the environment entries set on the window. |
| `LibTmux.NewWindowRequest.Index` | Gets the window index to create at. |
| `LibTmux.NewWindowRequest.KillExisting` | Gets whether an existing window at the index is replaced. |
| `LibTmux.NewWindowRequest.Name` | Gets the window name. |
| `LibTmux.NewWindowRequest.SelectExisting` | Gets whether an existing window is selected instead. |
| `LibTmux.NewWindowRequest.StartDirectory` | Gets the working directory for the first pane. |
| `LibTmux.NewWindowRequest.TargetWindow` | Gets the window to insert relative to. |
| `LibTmux.OwnedServerScope.Value` | Gets the owned server. |
| `LibTmux.OwnedSessionScope.Value` | Gets the owned session. |
| `LibTmux.OwnedWindowScope.Value` | Gets the owned window. |
| `LibTmux.Pane.Active` | Gets whether the pane is its window's active pane. |
| `LibTmux.Pane.AtBottom` | Gets whether the pane touches the bottom of its window. |
| `LibTmux.Pane.AtLeft` | Gets whether the pane touches the left of its window. |
| `LibTmux.Pane.AtRight` | Gets whether the pane touches the right of its window. |
| `LibTmux.Pane.AtTop` | Gets whether the pane touches the top of its window. |
| `LibTmux.Pane.CurrentCommand` | Gets the foreground command captured with this pane. |
| `LibTmux.Pane.CurrentPath` | Gets the current working directory captured with this pane. |
| `LibTmux.Pane.Dead` | Gets whether the pane's program has exited and the pane remains. |
| `LibTmux.Pane.DeadStatus` | Gets the exit status of a dead pane's program. |
| `LibTmux.Pane.Generation` | Gets the server generation captured with this pane. |
| `LibTmux.Pane.Height` | Gets the pane height captured with this handle. |
| `LibTmux.Pane.HistorySize` | Gets how many lines have scrolled into the pane's history. |
| `LibTmux.Pane.Hooks` | Gets the hooks of this pane. |
| `LibTmux.Pane.Id` | Gets the pane identifier. |
| `LibTmux.Pane.InMode` | Gets whether the pane is in a mode, such as copy mode. |
| `LibTmux.Pane.Index` | Gets the index this pane holds in its window. |
| `LibTmux.Pane.Left` | Gets the pane's left offset, in cells, from its window's edge. |
| `LibTmux.Pane.Options` | Gets the options of this pane. |
| `LibTmux.Pane.ProcessId` | Gets the process ID of the program the pane started. |
| `LibTmux.Pane.RawFormatFields` | Gets the tmux fields captured when this handle materialized. |
| `LibTmux.Pane.Server` | Gets the server that owns this pane. |
| `LibTmux.Pane.Session` | Gets the session containing this pane. |
| `LibTmux.Pane.StartCommand` | Gets the command the pane started, as tmux prints it, or empty for the default shell. |
| `LibTmux.Pane.Synchronized` | Gets whether keys typed into the pane go to every synchronized pane in its window. |
| `LibTmux.Pane.Title` | Gets the pane title captured with this handle. |
| `LibTmux.Pane.Top` | Gets the pane's top offset, in cells, from its window's edge. |
| `LibTmux.Pane.Tty` | Gets the terminal device the pane's program reads and writes, such as /dev/pts/3. |
| `LibTmux.Pane.Width` | Gets the pane width captured with this handle. |
| `LibTmux.Pane.Window` | Gets the window containing this pane, with captured scalar state. |
| `LibTmux.PaneId.Value` | Gets the nonnegative numeric value. |
| `LibTmux.PaneOutputSince.Lines` | The new lines, oldest first; none on a read that starts without a position. |
| `LibTmux.PaneOutputSince.LinesMissed` | Whether output may be missing: scrollback dropped lines before this read saw them, or the position could not be found again. is then what the pane shows rather than exactly what is new. |
| `LibTmux.PaneOutputSince.Position` | Where this read finished; pass it to the next read. |
| `LibTmux.PaneRunRequest.Command` | Gets the shell command. |
| `LibTmux.PaneRunRequest.KeepOutOfHistory` | Gets whether the line the shell reads starts with a space, which many shells keep out of history. |
| `LibTmux.PaneRunRequest.MaxOutputBytes` | Gets the maximum UTF-8 bytes of rendered output to return. |
| `LibTmux.PaneRunRequest.MaxOutputLines` | Gets the most recent rendered output lines to return. |
| `LibTmux.PaneRunRequest.Timeout` | Gets how long to wait for the command to finish. |
| `LibTmux.PaneRunResult.AnchorLost` | Gets whether the output cursor's previous grid anchor was lost. |
| `LibTmux.PaneRunResult.EffectiveTimeout` | Gets the completion-wait budget applied after dispatch. |
| `LibTmux.PaneRunResult.Elapsed` | How long the command ran, or how long it was waited for. |
| `LibTmux.PaneRunResult.ExitStatus` | The command's exit status, or null when it had not finished. |
| `LibTmux.PaneRunResult.LinesMissed` | Whether scrollback dropped output before it was read; then holds only what the pane still showed. |
| `LibTmux.PaneRunResult.OmittedOutputBytes` | Gets the number of UTF-8 output bytes omitted by output limits. |
| `LibTmux.PaneRunResult.OmittedOutputLines` | Gets the number of whole rendered lines omitted by output limits. |
| `LibTmux.PaneRunResult.Output` | Bounded rendered lines from the command, not byte-exact stdout or stderr. |
| `LibTmux.PaneRunResult.PaneExited` | Gets whether the pane's program exited before the command reported its status. |
| `LibTmux.PaneRunResult.PaneId` | Gets the pane that received the command. |
| `LibTmux.PaneRunResult.Started` | Whether the wrapper's begin marker was observed; false does not prove nonexecution. |
| `LibTmux.PaneRunResult.Succeeded` | Gets whether the command finished with exit status 0. |
| `LibTmux.PaneRunResult.TimedOut` | Whether the time allowed ran out first; the command may still be running. |
| `LibTmux.PaneWaitRequest.AllowPollingFallback` | Permits observable timed reads when the control stream fails. |
| `LibTmux.PaneWaitRequest.MaxOutputBytes` | Gets the maximum UTF-8 bytes returned in the tail, from 1 through 1048576. |
| `LibTmux.PaneWaitRequest.Patterns` | Gets patterns that end the wait; none means any new output does. |
| `LibTmux.PaneWaitRequest.StopPatterns` | Gets stop patterns, checked before wanted patterns even at entry. |
| `LibTmux.PaneWaitRequest.TailLines` | Gets the maximum recent rendered lines returned, from 1 through 1000. |
| `LibTmux.PaneWaitRequest.Timeout` | Gets the total time allowed, including attach and captures. |
| `LibTmux.PaneWaitResult.AnchorLost` | Gets whether the previous grid anchor was lost. |
| `LibTmux.PaneWaitResult.EffectiveTimeout` | Gets the requested time budget applied to this wait. |
| `LibTmux.PaneWaitResult.Elapsed` | How long the wait ran. |
| `LibTmux.PaneWaitResult.EventsDropped` | Gets session events dropped during this wait. |
| `LibTmux.PaneWaitResult.Found` | Gets whether the awaited text appeared, before or during the wait. |
| `LibTmux.PaneWaitResult.LinesMissed` | Gets whether scrollback or event loss may have hidden lines. |
| `LibTmux.PaneWaitResult.OmittedTailBytes` | Gets how many UTF-8 tail bytes were omitted by limits. |
| `LibTmux.PaneWaitResult.OmittedTailLines` | Gets how many complete tail lines were omitted by limits. |
| `LibTmux.PaneWaitResult.Outcome` | How the wait ended. |
| `LibTmux.PaneWaitResult.PaneId` | Gets the watched pane's typed ID. |
| `LibTmux.PaneWaitResult.Pattern` | The original pattern spelling that matched, when one did. |
| `LibTmux.PaneWaitResult.PollingFallback` | Gets whether this wait used explicitly permitted polling. |
| `LibTmux.PaneWaitResult.PollingInterval` | Gets the timed-read interval when fallback was used. |
| `LibTmux.PaneWaitResult.Tail` | Gets an owned, bounded tail of rendered pane lines. |
| `LibTmux.PasteBufferRequest.Bracketed` | Gets whether the paste is bracketed. |
| `LibTmux.PasteBufferRequest.DeleteAfter` | Gets whether the buffer is deleted once pasted. |
| `LibTmux.PasteBufferRequest.Name` | Gets the buffer to paste, or null for the most recent. |
| `LibTmux.PasteBufferRequest.RawBytes` | Gets whether the bytes are pasted without translation. |
| `LibTmux.PasteBufferRequest.Separator` | Gets the separator used between lines. |
| `LibTmux.PasteBufferRequest.UseLineFeedSeparator` | Gets whether line feeds separate the lines. |
| `LibTmux.PipePaneRequest.Command` | Gets the command to pipe through, or null to stop piping. |
| `LibTmux.PipePaneRequest.InputOnly` | Gets whether only pane input is piped. |
| `LibTmux.PipePaneRequest.OutputOnly` | Gets whether only pane output is piped. |
| `LibTmux.PipePaneRequest.Toggle` | Gets whether an identical existing pipe is stopped instead. |
| `LibTmux.PsmuxCaptureOptions.EndLine` | Gets the last line to capture. |
| `LibTmux.PsmuxCaptureOptions.EscapeSequences` | Gets whether terminal escape sequences are preserved. |
| `LibTmux.PsmuxCaptureOptions.JoinWrappedLines` | Gets whether wrapped screen rows are joined. |
| `LibTmux.PsmuxCaptureOptions.StartLine` | Gets the first line to capture. |
| `LibTmux.PsmuxConnectionOptions.DataDirectory` | Gets the canonical isolated data-directory path on a fixed local Windows drive. |
| `LibTmux.PsmuxConnectionOptions.ExecutablePath` | Gets the local absolute psmux client executable path. |
| `LibTmux.PsmuxConnectionOptions.ExpectedBinarySha256` | Gets the expected executable SHA-256 in lowercase hexadecimal. |
| `LibTmux.PsmuxConnectionOptions.Logger` | Gets the optional connection logger. |
| `LibTmux.PsmuxConnectionOptions.NamespaceName` | Gets the explicit non-default psmux namespace. |
| `LibTmux.PsmuxPane.Height` | Gets the captured height in rows. |
| `LibTmux.PsmuxPane.Id` | Gets the captured pane identifier. |
| `LibTmux.PsmuxPane.Index` | Gets the captured pane index. |
| `LibTmux.PsmuxPane.Server` | Gets the psmux endpoint that produced this observation. |
| `LibTmux.PsmuxPane.SessionId` | Gets the captured parent session identifier. |
| `LibTmux.PsmuxPane.Title` | Gets the captured pane title. |
| `LibTmux.PsmuxPane.Width` | Gets the captured width in columns. |
| `LibTmux.PsmuxPane.WindowId` | Gets the captured parent window identifier. |
| `LibTmux.PsmuxServer.ConnectionOptions` | Gets the connection settings used for this observation. |
| `LibTmux.PsmuxServer.Version` | Gets the psmux compatibility version reported at connection time. |
| `LibTmux.PsmuxSession.Attached` | Gets whether a client was attached when the session was read. |
| `LibTmux.PsmuxSession.Id` | Gets the captured session identifier. |
| `LibTmux.PsmuxSession.Name` | Gets the captured session name. |
| `LibTmux.PsmuxSession.Server` | Gets the psmux endpoint that produced this observation. |
| `LibTmux.PsmuxWindow.Height` | Gets the captured height in rows. |
| `LibTmux.PsmuxWindow.Id` | Gets the captured window identifier. |
| `LibTmux.PsmuxWindow.Index` | Gets the captured window index. |
| `LibTmux.PsmuxWindow.Name` | Gets the captured window name. |
| `LibTmux.PsmuxWindow.Server` | Gets the psmux endpoint that produced this observation. |
| `LibTmux.PsmuxWindow.SessionId` | Gets the captured parent session identifier. |
| `LibTmux.PsmuxWindow.Width` | Gets the captured width in columns. |
| `LibTmux.Query.QueryDocument.RequiredSnapshotDepth` | Gets the snapshot depth this predicate needs to evaluate. |
| `LibTmux.Query.QueryDocument.Schema` | Gets the wire schema identifier. |
| `LibTmux.Query.QueryDocument.Target` | Gets the object the predicate selects. |
| `LibTmux.Query.QueryDocument.Version` | Gets the wire schema version. |
| `LibTmux.Query.QueryFieldDescriptor.Cardinality` | Gets the relation cardinality, or null for a scalar-only field. |
| `LibTmux.Query.QueryFieldDescriptor.IsNullable` | Gets whether the captured native scalar can be null, or null without a scalar binding. |
| `LibTmux.Query.QueryFieldDescriptor.MinimumSnapshotDepth` | Gets the field's minimum hierarchy capture depth, or null outside that hierarchy. |
| `LibTmux.Query.QueryFieldDescriptor.Operators` | Gets the accepted wire operation names for this field. |
| `LibTmux.Query.QueryFieldDescriptor.RelatedTarget` | Gets the related target kind, or null for a scalar-only field. |
| `LibTmux.Query.QueryFieldDescriptor.RelationPropertyPath` | Gets the native relation property path, or null without a relation binding. |
| `LibTmux.Query.QueryFieldDescriptor.ScalarPropertyPath` | Gets the native scalar property path, or null without a scalar binding. |
| `LibTmux.Query.QueryFieldDescriptor.Target` | Gets the target that owns this field. |
| `LibTmux.Query.QueryFieldDescriptor.ValueKind` | Gets the scalar type, or null for a to-one relation. |
| `LibTmux.Query.QueryFieldDescriptor.WireName` | Gets the field name used in query JSON. |
| ``LibTmux.Query.QueryPlan`1.DaemonVersion`` | Gets the daemon version against which this plan was prepared. |
| ``LibTmux.Query.QueryPlan`1.Document`` | Gets the complete portable predicate. |
| ``LibTmux.Query.QueryPlan`1.FallbackReasons`` | Gets reasons why some or all predicate evaluation remains local. |
| ``LibTmux.Query.QueryPlan`1.Pushdown`` | Gets the requested evaluation mode. |
| ``LibTmux.Query.QueryPlan`1.PushedPredicate`` | Gets the predicate evaluated in tmux, or null when evaluation is local. |
| ``LibTmux.Query.QueryPlan`1.RequiredFields`` | Gets every scalar or relation field referenced by this query. |
| ``LibTmux.Query.QueryPlan`1.RequiredSnapshotDepth`` | Gets the complete hierarchy depth required for local evaluation. |
| ``LibTmux.Query.QueryPlan`1.ResidualPredicate`` | Gets the predicate evaluated locally, or null when evaluation is entirely in tmux. |
| ``LibTmux.Query.QueryResult`1.Count`` | Inherits the base member contract. |
| ``LibTmux.Query.QueryResult`1.Item(System.Int32)`` | Inherits the base member contract. |
| ``LibTmux.Query.QueryResult`1.Snapshot`` | Gets the complete captured graph, including unselected entities. |
| `LibTmux.ResizePaneRequest.Adjustment` | Gets how many cells to move the edge by. |
| `LibTmux.ResizePaneRequest.Direction` | Gets the edge to move. |
| `LibTmux.ResizePaneRequest.Height` | Gets the explicit height in cells or as a percentage. |
| `LibTmux.ResizePaneRequest.Mouse` | Gets whether the resize follows the mouse. |
| `LibTmux.ResizePaneRequest.TrimBelow` | Gets whether lines below the cursor are trimmed. |
| `LibTmux.ResizePaneRequest.Width` | Gets the explicit width in cells or as a percentage. |
| `LibTmux.ResizePaneRequest.Zoom` | Gets whether the pane's zoom is toggled. |
| `LibTmux.ResizeWindowRequest.Adjustment` | Gets how many cells to move the edge by. |
| `LibTmux.ResizeWindowRequest.Direction` | Gets the edge to move. |
| `LibTmux.ResizeWindowRequest.Height` | Gets the explicit height. |
| `LibTmux.ResizeWindowRequest.Mode` | Gets the sizing to follow against the window's clients. |
| `LibTmux.ResizeWindowRequest.Width` | Gets the explicit width. |
| `LibTmux.RespawnRequest.Command` | Gets the command to run, or null to reuse the original. |
| `LibTmux.RespawnRequest.Environment` | Gets the environment entries set on the respawned target. |
| `LibTmux.RespawnRequest.KillExistingProcess` | Gets whether a running process is killed first. |
| `LibTmux.RespawnRequest.StartDirectory` | Gets the working directory to respawn in. |
| `LibTmux.RunShellRequest.Arguments` | Gets arguments passed to it without a shell in between. |
| `LibTmux.RunShellRequest.AsTmuxCommand` | Gets whether the text is a tmux command rather than a shell one. |
| `LibTmux.RunShellRequest.Background` | Gets whether tmux returns without waiting for it. |
| `LibTmux.RunShellRequest.Command` | Gets the command to run. |
| `LibTmux.RunShellRequest.Delay` | Gets how long tmux waits before starting it. |
| `LibTmux.RunShellRequest.ShowStandardError` | Gets whether its error output is shown too. |
| `LibTmux.RunShellRequest.TargetPane` | Gets the pane the command runs against. |
| `LibTmux.RunShellRequest.WorkingDirectory` | Gets the directory it starts in. |
| `LibTmux.SelectLayoutRequest.Layout` | Gets the named layout, or a layout string tmux dumped. |
| `LibTmux.SelectLayoutRequest.Mode` | Gets the layout change that needs no name. |
| `LibTmux.SelectPaneRequest.Direction` | Gets which pane to move to. |
| `LibTmux.SelectPaneRequest.InputEnabled` | Gets whether input is enabled, disabled, or left alone. |
| `LibTmux.SelectPaneRequest.KeepZoom` | Gets whether a zoomed pane stays zoomed. |
| `LibTmux.SelectPaneRequest.Last` | Gets whether the last active pane is selected. |
| `LibTmux.SelectPaneRequest.Mark` | Gets whether the pane is marked, unmarked, or left alone. |
| `LibTmux.SendKeysRequest.CopyModeCommand` | Gets the copy-mode command to send instead of text. |
| `LibTmux.SendKeysRequest.Enter` | Gets whether Enter follows the text. |
| `LibTmux.SendKeysRequest.ExpandFormats` | Gets whether the text is expanded as a format. |
| `LibTmux.SendKeysRequest.HexKeys` | Gets whether key names are read as hexadecimal. |
| `LibTmux.SendKeysRequest.KeyName` | Gets whether the text names a key rather than a string. |
| `LibTmux.SendKeysRequest.Literal` | Gets whether the text is sent verbatim rather than as key names. |
| `LibTmux.SendKeysRequest.Repeat` | Gets how many times the keys repeat. |
| `LibTmux.SendKeysRequest.Reset` | Gets whether the pane's terminal state is reset first. |
| `LibTmux.SendKeysRequest.SuppressHistory` | Gets whether the shell is asked not to record the line. |
| `LibTmux.SendKeysRequest.TargetClient` | Gets the client whose keys are sent. |
| `LibTmux.SendKeysRequest.Text` | Gets the text or key names to send. |
| `LibTmux.Server.Buffers` | Gets the paste buffers of this server. |
| `LibTmux.Server.Clients` | Gets the clients this handle captured. |
| `LibTmux.Server.ConnectionOptions` | Gets the connection options. |
| `LibTmux.Server.DaemonVersion` | Gets the daemon version read by inspection, or null when it was not acquired. |
| `LibTmux.Server.EndpointArguments` | Gets the endpoint selection arguments -- -L, -S, or a configuration file flag -- this handle's connection resolved. |
| `LibTmux.Server.Environment` | Gets the environment new sessions inherit from. |
| `LibTmux.Server.Generation` | Gets the materialized server generation. |
| `LibTmux.Server.Hooks` | Gets the hooks of this server. |
| `LibTmux.Server.IsMaterialized` | Gets whether this handle has discovered a live server. |
| `LibTmux.Server.Keys` | Gets the key bindings of this server. |
| `LibTmux.Server.Options` | Gets the options of this server. |
| `LibTmux.Server.Panes` | Gets the panes this handle captured, across every window. |
| `LibTmux.Server.Sessions` | Gets the sessions this handle captured. |
| `LibTmux.Server.SnapshotMetadata` | Gets acquisition metadata, or null when this handle was not captured. |
| `LibTmux.Server.Version` | Gets the tmux version this handle was checked on. |
| `LibTmux.Server.Windows` | Gets the windows this handle captured, across every session. |
| `LibTmux.ServerAccessRequest.AllowUser` | Gets the user to grant access to. |
| `LibTmux.ServerAccessRequest.DenyUser` | Gets the user to take access from. |
| `LibTmux.ServerAccessRequest.List` | Gets whether the current list is reported. |
| `LibTmux.ServerAccessRequest.ReadOnly` | Gets whether the granted user may only look. |
| `LibTmux.ServerAccessRequest.ReadWrite` | Gets whether the granted user may also act. |
| `LibTmux.ServerConnectionOptions.ChildEnvironment` | Gets the child-process environment overrides. |
| `LibTmux.ServerConnectionOptions.ColorMode` | Gets the requested tmux color mode. |
| `LibTmux.ServerConnectionOptions.CommandTimeout` | Gets how long one tmux command may run, or null to wait indefinitely. |
| `LibTmux.ServerConnectionOptions.ConfigurationFile` | Gets the tmux configuration file. |
| `LibTmux.ServerConnectionOptions.ControlModeEventBufferCapacity` | Gets how many control-mode events are buffered before pane output is dropped. |
| `LibTmux.ServerConnectionOptions.ControlModeEventBufferMaxBytes` | Gets the UTF-8 payload byte ceiling for buffered control-mode notifications. |
| `LibTmux.ServerConnectionOptions.Default` | Gets conventional connection defaults. |
| `LibTmux.ServerConnectionOptions.InitializeAsync` | Gets the post-connect initializer. |
| `LibTmux.ServerConnectionOptions.Interceptor` | Gets what every tmux invocation on this connection passes through, or null. |
| `LibTmux.ServerConnectionOptions.Logger` | Gets the connection logger. |
| `LibTmux.ServerConnectionOptions.MaxCapturedBytesPerStream` | Gets the largest output one command may capture, in bytes. |
| `LibTmux.ServerConnectionOptions.SocketName` | Gets the explicit socket name. |
| `LibTmux.ServerConnectionOptions.SocketNameFactory` | Gets the deferred socket-name factory. |
| `LibTmux.ServerConnectionOptions.SocketPath` | Gets the explicit socket path. |
| `LibTmux.ServerConnectionOptions.TmuxBinaryPath` | Gets the tmux executable path. |
| `LibTmux.ServerConnectionOptions.TransportMode` | Gets how one-shot commands reach tmux. |
| `LibTmux.ServerGeneration.ProcessId` | Gets the tmux daemon process identifier. |
| `LibTmux.ServerGeneration.StartTime` | Gets the tmux daemon start time. |
| `LibTmux.ServerMirror.Current` | Gets the latest published view. |
| `LibTmux.ServerMirror.Failure` | Gets why the mirror ended, when something other than disposal ended it. |
| `LibTmux.ServerMirror.IsEnded` | Gets whether the mirror has stopped publishing, because it was disposed or its anchor has gone. |
| `LibTmux.ServerMirrorView.Clients` | The clients attached when it was captured. |
| `LibTmux.ServerMirrorView.Epoch` | How many views the mirror published before this one. |
| `LibTmux.ServerMirrorView.Server` | The server as the rebuild captured it, down to its panes. |
| `LibTmux.Session.ActivePane` | Gets the captured active pane, or an uncaptured relation. |
| `LibTmux.Session.ActiveWindow` | Gets the captured active window, or an uncaptured relation. |
| `LibTmux.Session.Attached` | Gets whether a client was attached when this session was read. |
| `LibTmux.Session.Environment` | Gets the environment panes created in this session inherit from. |
| `LibTmux.Session.Generation` | Gets the server generation captured with this session. |
| `LibTmux.Session.Hooks` | Gets the hooks of this session. |
| `LibTmux.Session.Id` | Gets the session identifier. |
| `LibTmux.Session.Name` | Gets the session name captured with this handle. |
| `LibTmux.Session.Options` | Gets the options of this session. |
| `LibTmux.Session.Panes` | Gets the panes the capture found in this session. |
| `LibTmux.Session.RawFormatFields` | Gets the tmux fields captured when this handle materialized. |
| `LibTmux.Session.Server` | Gets the server that owns this session. |
| `LibTmux.Session.Windows` | Gets the windows the capture found in this session. |
| `LibTmux.SessionCreationResult.InitialPaneId` | Gets the initial pane identifier from the creation reply. |
| `LibTmux.SessionCreationResult.InitialWindowId` | Gets the initial window identifier from the creation reply. |
| `LibTmux.SessionCreationResult.InitialWindowIndex` | Gets the initial window's session-relative index from the creation reply. |
| `LibTmux.SessionCreationResult.Session` | Gets the created session, bound to the daemon that acknowledged creation. |
| `LibTmux.SessionId.Value` | Gets the nonnegative numeric value. |
| `LibTmux.SessionWindowEdge.Key` | Gets the session, window and index this edge joins. |
| `LibTmux.SessionWindowEdge.Ordinal` | Gets the edge's position in the session's window order. |
| `LibTmux.SessionWindowEdge.SessionId` | Gets the session the window is linked into. |
| `LibTmux.SessionWindowEdge.WindowId` | Gets the linked window. |
| `LibTmux.SessionWindowEdge.WindowIndex` | Gets the tmux window index inside the session. |
| `LibTmux.SetHookRequest.Append` | Gets whether the command joins the hook's existing entries. |
| `LibTmux.SetHookRequest.Global` | Gets whether the global table is set instead of the local one. |
| `LibTmux.SetHookRequest.Name` | Gets the hook name, optionally with an array index. |
| `LibTmux.SetHookRequest.RunImmediately` | Gets whether tmux also runs the command now. |
| `LibTmux.SetHookRequest.Scope` | Gets the scope to set in, or null for the owner's own. |
| `LibTmux.SetHookRequest.Unset` | Gets whether the hook is removed rather than set. |
| `LibTmux.SetHookRequest.Value` | Gets the tmux command to run when the hook fires. |
| `LibTmux.SetHooksRequest.ClearExisting` | Gets whether entries already there are removed first. |
| `LibTmux.SetHooksRequest.Global` | Gets whether the global table is set instead of the local one. |
| `LibTmux.SetHooksRequest.Name` | Gets the hook name, without an index. |
| `LibTmux.SetHooksRequest.Scope` | Gets the scope to set in, or null for the owner's own. |
| `LibTmux.SetHooksRequest.Values` | Gets the command to place at each index. |
| `LibTmux.SetOptionRequest.Append` | Gets whether the value is appended to the existing one. |
| `LibTmux.SetOptionRequest.ExpandFormat` | Gets whether tmux expands the value as a format before storing it. |
| `LibTmux.SetOptionRequest.Global` | Gets whether the global table is set instead of the local one. |
| `LibTmux.SetOptionRequest.Name` | Gets the option to set, optionally with an array index. |
| `LibTmux.SetOptionRequest.PreventOverwrite` | Gets whether an already-set option is left alone. |
| `LibTmux.SetOptionRequest.Quiet` | Gets whether a rejected option is answered with nothing instead of an error. |
| `LibTmux.SetOptionRequest.Scope` | Gets the scope to set in, or null for the owner's own. |
| `LibTmux.SetOptionRequest.Value` | Gets the value to store. |
| `LibTmux.SnapshotMetadata.CompletedAtUtc` | Gets the UTC clock reading after graph assembly completed. |
| `LibTmux.SnapshotMetadata.Depth` | Gets the requested depth that was successfully acquired. |
| `LibTmux.SnapshotMetadata.Elapsed` | Gets the acquisition duration measured with a monotonic clock. |
| `LibTmux.SnapshotMetadata.Generation` | Gets the daemon generation that answered the acquisition. |
| `LibTmux.SnapshotMetadata.StartedAtUtc` | Gets the UTC clock reading before acquisition began. |
| `LibTmux.SplitPaneRequest.ActiveBorderStyle` | Gets the border style while the pane is active. |
| `LibTmux.SplitPaneRequest.Attach` | Gets whether the new pane becomes active. |
| `LibTmux.SplitPaneRequest.Command` | Gets the command the new pane runs. |
| `LibTmux.SplitPaneRequest.Direction` | Gets where the new pane goes. |
| `LibTmux.SplitPaneRequest.Empty` | Gets whether the pane starts with no command. |
| `LibTmux.SplitPaneRequest.Environment` | Gets the environment entries set on the new pane. |
| `LibTmux.SplitPaneRequest.ExpectedWindowId` | Gets the window that must contain the target pane at dispatch. |
| `LibTmux.SplitPaneRequest.FullWindow` | Gets whether the split spans the whole window. |
| `LibTmux.SplitPaneRequest.InactiveBorderStyle` | Gets the border style while it is not. |
| `LibTmux.SplitPaneRequest.KeepOpen` | Gets whether the pane stays after its command exits. |
| `LibTmux.SplitPaneRequest.Message` | Gets the message shown in the pane. |
| `LibTmux.SplitPaneRequest.Size` | Gets the explicit size in cells or as a percentage. |
| `LibTmux.SplitPaneRequest.StartDirectory` | Gets the working directory for the new pane. |
| `LibTmux.SplitPaneRequest.Style` | Gets the pane style. |
| `LibTmux.SplitPaneRequest.Target` | Gets the pane to split, or null for the active one. |
| `LibTmux.SplitPaneRequest.Zoom` | Gets whether the new pane is zoomed. |
| `LibTmux.StaleServerGenerationException.Actual` | Gets the generation currently serving the endpoint, or when it could not be observed. |
| `LibTmux.StaleServerGenerationException.Expected` | Gets the generation expected by the stale handle. |
| `LibTmux.SwapPaneRequest.Detach` | Gets whether the swapped pane is left unselected. |
| `LibTmux.SwapPaneRequest.Direction` | Gets the neighbour to swap with instead. |
| `LibTmux.SwapPaneRequest.KeepZoom` | Gets whether a zoomed pane stays zoomed. |
| `LibTmux.SwapPaneRequest.Target` | Gets the pane to swap with. |
| `LibTmux.TmuxBuffer.Name` | Gets the buffer name. |
| `LibTmux.TmuxBuffer.Sample` | Gets the start of its contents, as tmux chose to show it. |
| `LibTmux.TmuxBuffer.Size` | Gets how many bytes it holds. |
| `LibTmux.TmuxChain.Commands` | Gets the commands this chain will run, in order. |
| `LibTmux.TmuxCleanupException.CleanupFailure` | Gets the cleanup failure. |
| `LibTmux.TmuxCleanupException.ClientProcessId` | Gets the disposable client process identifier. |
| `LibTmux.TmuxCleanupException.OriginalCancellation` | Gets the original cancellation. |
| `LibTmux.TmuxClientDetachedNotification.ClientName` | The detached client name. |
| `LibTmux.TmuxClientSessionChangedNotification.ClientName` | The client name. |
| `LibTmux.TmuxClientSessionChangedNotification.SessionId` | The session the client switched to. |
| `LibTmux.TmuxClientSessionChangedNotification.SessionName` | The session name. |
| `LibTmux.TmuxCommand.Arguments` | Gets the arguments, separated as tmux will receive them. |
| `LibTmux.TmuxCommand.Name` | Gets the tmux command name. |
| `LibTmux.TmuxCommand.RequiredGeneration` | Gets the server generation this command's target belongs to. |
| `LibTmux.TmuxCommandException.Result` | Gets the inspectable command result. |
| `LibTmux.TmuxCommandNotFoundException.TmuxBinaryPath` | Gets the configured tmux executable path. |
| `LibTmux.TmuxCommandResult.Arguments` | Gets the logical tmux arguments. |
| `LibTmux.TmuxCommandResult.ExitCode` | Gets the client exit code. |
| `LibTmux.TmuxCommandResult.StandardError` | Gets the exact standard-error bytes. |
| `LibTmux.TmuxCommandResult.StandardErrorLines` | Gets the projected standard-error lines. |
| `LibTmux.TmuxCommandResult.StandardOutput` | Gets the exact standard-output bytes. |
| `LibTmux.TmuxCommandResult.StandardOutputLines` | Gets the projected standard-output lines. |
| `LibTmux.TmuxEnvironmentEntry.IsRemoved` | Gets whether tmux strips this variable from new panes. |
| `LibTmux.TmuxEnvironmentEntry.Name` | Gets the variable name. |
| `LibTmux.TmuxEnvironmentEntry.Value` | Gets the value, or null when the variable is marked removed. |
| `LibTmux.TmuxEventsDroppedEvent.Count` | The discarded events represented by this report. |
| `LibTmux.TmuxEventsDroppedEvent.OnlyOutput` | Gets whether this report proves that only pane output was lost. |
| `LibTmux.TmuxEventsDroppedEvent.TotalDropped` | The cumulative events discarded by this client when the report was created. |
| `LibTmux.TmuxExitEvent.Reason` | Why tmux said it ended, when it said anything. It is silent for an ordinary exit. For an abnormal one tmux sometimes names a reason and sometimes does not: a server another client killed, for one, sends a bare %exit with none. A null can also mean the reason exceeded the event buffer's byte limit; a preceding dropped-event notice reports that loss. |
| `LibTmux.TmuxHook.Name` | Gets the hook name, without an index. |
| `LibTmux.TmuxHook.Values` | Gets the commands it runs, in the order tmux reported. |
| `LibTmux.TmuxHookEntry.Command` | Gets the tmux command, as tmux prints it. |
| `LibTmux.TmuxHookEntry.Index` | Gets where the command sits in the hook's order. |
| `LibTmux.TmuxHooks.Scope` | Gets the scope these hooks are read and written in by default. |
| `LibTmux.TmuxInvocation.Arguments` | Gets the arguments tmux receives. |
| `LibTmux.TmuxLayoutChangedNotification.Flags` | The raw window flags, or empty when omitted. |
| `LibTmux.TmuxLayoutChangedNotification.Layout` | The full window layout. |
| `LibTmux.TmuxLayoutChangedNotification.VisibleLayout` | The visible window layout. |
| `LibTmux.TmuxLayoutChangedNotification.WindowId` | The window. |
| `LibTmux.TmuxMenuItem.Command` | Gets the tmux command it runs. |
| `LibTmux.TmuxMenuItem.Key` | Gets the key that chooses it. |
| `LibTmux.TmuxMenuItem.Name` | Gets the text shown for the item. |
| `LibTmux.TmuxNotificationEvent.Arguments` | The words tmux printed after the name. |
| `LibTmux.TmuxNotificationEvent.Name` | The notification name without its leading percent, such as window-add. |
| `LibTmux.TmuxObjectNotFoundException.Target` | Gets the missing tmux target. |
| `LibTmux.TmuxOperationCanceledException.ClientProcessId` | Gets the disposable client process identifier. |
| `LibTmux.TmuxOperationCanceledException.CommandMayHaveExecuted` | Gets whether tmux may have observed the command. |
| `LibTmux.TmuxOption.Index` | Gets the array index, or null for an option that is not an array. |
| `LibTmux.TmuxOption.Inherited` | Gets whether the value came from a parent scope. |
| `LibTmux.TmuxOption.Name` | Gets the option name, without index or inheritance marker. |
| `LibTmux.TmuxOption.Value` | Gets the value tmux reported. |
| `LibTmux.TmuxOptionException.OptionName` | Gets the option tmux was asked about. |
| `LibTmux.TmuxOptionKey.AutomaticRename` | Gets whether a window renames itself after what its pane runs; a window option. |
| `LibTmux.TmuxOptionKey.BaseIndex` | Gets the index a session's first window gets; a session option. |
| `LibTmux.TmuxOptionKey.EscapeTime` | Gets how many milliseconds tmux waits after an escape for a key sequence; a server option. |
| `LibTmux.TmuxOptionKey.HistoryLimit` | Gets how many lines of scrollback a pane keeps; a session option. |
| `LibTmux.TmuxOptionKey.Mouse` | Gets whether tmux captures the mouse; a session option. |
| `LibTmux.TmuxOptionKey.SynchronizePanes` | Gets whether keys typed into one pane go to every pane in its window; a window or pane option. |
| ``LibTmux.TmuxOptionKey`1.Name`` | Gets the option's name, as tmux spells it. |
| `LibTmux.TmuxOptionValue.Boolean` | Gets the flag reading, or null when the value is not a flag. |
| `LibTmux.TmuxOptionValue.Integer` | Gets the whole-number reading, or null when the value is not one. |
| `LibTmux.TmuxOptionValue.Raw` | Gets the unescaped text tmux reported, or null when it reported none. |
| `LibTmux.TmuxOptionValue.State` | Gets whether the value is absent, a flag, or ordinary text. |
| `LibTmux.TmuxOptions.Scope` | Gets the scope these options are read and written in by default. |
| `LibTmux.TmuxOutputEvent.Data` | The text, with tmux's escaping already decoded. It is a fragment of a stream rather than a line: tmux sends whatever it has, so a single write by the program in the pane can arrive split across events and one event can carry several lines. |
| `LibTmux.TmuxOutputEvent.PaneId` | The pane that produced the output. |
| `LibTmux.TmuxPaneContinuedEvent.PaneId` | The resumed pane. |
| `LibTmux.TmuxPaneException.PaneId` | Gets the pane the request named. |
| `LibTmux.TmuxPaneGoneEvent.PaneId` | The pane that is gone. |
| `LibTmux.TmuxPaneModeChangedNotification.PaneId` | The affected pane. |
| `LibTmux.TmuxPanePausedEvent.PaneId` | The paused pane. |
| `LibTmux.TmuxPasteBufferChangedNotification.Name` | The buffer name. |
| `LibTmux.TmuxPasteBufferDeletedNotification.Name` | The buffer name. |
| `LibTmux.TmuxProtocolException.Payload` | Gets what tmux sent that could not be read. |
| `LibTmux.TmuxSessionChangedNotification.Name` | The session name. |
| `LibTmux.TmuxSessionChangedNotification.SessionId` | The newly attached session. |
| `LibTmux.TmuxSessionExistsException.SessionName` | Gets the session name that is already in use. |
| `LibTmux.TmuxSessionRenamedNotification.Name` | The new session name. |
| `LibTmux.TmuxSessionRenamedNotification.SessionId` | The renamed session. |
| `LibTmux.TmuxSessionWindowChangedNotification.SessionId` | The session. |
| `LibTmux.TmuxSessionWindowChangedNotification.WindowId` | The new active window. |
| `LibTmux.TmuxSize.IsPercent` | Gets whether is a percentage rather than a cell count. |
| `LibTmux.TmuxSize.Value` | Gets the positive numeric value, or zero for . |
| `LibTmux.TmuxSubscriptionChangedNotification.Name` | The subscription name. |
| `LibTmux.TmuxSubscriptionChangedNotification.PaneId` | The pane identifier, or null when tmux printed -. |
| `LibTmux.TmuxSubscriptionChangedNotification.SessionId` | The session reported for the change. |
| `LibTmux.TmuxSubscriptionChangedNotification.Value` | The expanded format value after :. |
| `LibTmux.TmuxSubscriptionChangedNotification.WindowId` | The window identifier, or null when tmux printed -. |
| `LibTmux.TmuxSubscriptionChangedNotification.WindowIndex` | The window index, or null when tmux printed -. |
| `LibTmux.TmuxTransportException.Arguments` | Gets the logical tmux arguments. |
| `LibTmux.TmuxUnsupportedOnReleaseException.ActualVersion` | Gets the running tmux release. |
| `LibTmux.TmuxUnsupportedOnReleaseException.CapabilityId` | Gets the capability or workaround id in capabilities.json, or null when none covers the refusal. |
| `LibTmux.TmuxUnsupportedOnReleaseException.Command` | Gets the refused tmux command, or null when the refusal is not about one command. |
| `LibTmux.TmuxUnsupportedOnReleaseException.SafeReleases` | Gets the releases where the command is safe, such as 3.4 or newer. |
| `LibTmux.TmuxVersion.IsValid` | Gets whether this value contains a parsed tmux version. |
| `LibTmux.TmuxVersion.Major` | Gets the parsed major version. |
| `LibTmux.TmuxVersion.Minor` | Gets the parsed minor version. |
| `LibTmux.TmuxVersion.Raw` | Gets the exact normalized tmux version text. |
| `LibTmux.TmuxVersion.Suffix` | Gets the exact preserved suffix projection. |
| `LibTmux.TmuxVersionTooLowException.RequiredVersion` | Gets the required tmux version. |
| `LibTmux.TmuxWaitChannel.Channel` | Gets the channel being waited on. |
| `LibTmux.TmuxWaitChannel.Signalled` | Gets whether the wait completed before withdrawal began. |
| `LibTmux.TmuxWaitTimeoutException.Timeout` | Gets the expired timeout. |
| `LibTmux.TmuxWindowAddedNotification.Linked` | for window-add; for unlinked-window-add. |
| `LibTmux.TmuxWindowAddedNotification.WindowId` | The added window. |
| `LibTmux.TmuxWindowClosedNotification.Linked` | for window-close; for unlinked-window-close. |
| `LibTmux.TmuxWindowClosedNotification.WindowId` | The closed window. |
| `LibTmux.TmuxWindowException.WindowId` | Gets the window the request named. |
| `LibTmux.TmuxWindowPaneChangedNotification.PaneId` | The new active pane. |
| `LibTmux.TmuxWindowPaneChangedNotification.WindowId` | The window. |
| `LibTmux.TmuxWindowRenamedNotification.Linked` | for window-renamed; for unlinked-window-renamed. |
| `LibTmux.TmuxWindowRenamedNotification.Name` | The new window name. |
| `LibTmux.TmuxWindowRenamedNotification.WindowId` | The renamed window. |
| `LibTmux.UnbindKeyRequest.All` | Gets whether every binding in the table goes. |
| `LibTmux.UnbindKeyRequest.Key` | Gets the key to unbind, or null when removing them all. |
| `LibTmux.UnbindKeyRequest.KeyTable` | Gets the key table, or null for the prefix table. |
| `LibTmux.UnbindKeyRequest.Quiet` | Gets whether an absent binding is passed over in silence. |
| `LibTmux.UnsafeTmuxFilter.Value` | The raw tmux -f filter text. |
| `LibTmux.UnsetOptionRequest.Global` | Gets whether the global table is unset instead of the local one. |
| `LibTmux.UnsetOptionRequest.Name` | Gets the option to unset, optionally with an array index. |
| `LibTmux.UnsetOptionRequest.Quiet` | Gets whether a missing option is answered with nothing instead of an error. |
| `LibTmux.UnsetOptionRequest.Scope` | Gets the scope to unset in, or null for the owner's own. |
| `LibTmux.UnsetOptionRequest.UnsetPaneOverrides` | Gets whether every pane's override of the option goes too. |
| `LibTmux.UnsupportedQueryExpressionException.Expression` | Gets the expression that could not be translated. |
| `LibTmux.WaitForRequest.Channel` | Gets the channel name. |
| `LibTmux.WaitForRequest.Mode` | Gets what to do with it. |
| `LibTmux.Window.Active` | Gets whether this captured placement is the selected window in its session. |
| `LibTmux.Window.ActivePane` | Gets the captured active pane, or an uncaptured relation. |
| `LibTmux.Window.ActivityAlert` | Gets whether the window printed since it was last the current window. |
| `LibTmux.Window.BellAlert` | Gets whether a bell rang in the window since it was last the current window. |
| `LibTmux.Window.Edge` | Gets where this window sits in the session it was read from. |
| `LibTmux.Window.EntityKey` | Gets the session, window and index this handle names together. |
| `LibTmux.Window.Flags` | Gets the window's flags as its status line shows them, such as * for the current window. |
| `LibTmux.Window.Generation` | Gets the server generation captured with this window. |
| `LibTmux.Window.Height` | Gets the window height captured with this handle. |
| `LibTmux.Window.Hooks` | Gets the hooks of this window. |
| `LibTmux.Window.Id` | Gets the window identifier. |
| `LibTmux.Window.Index` | Gets the index this window holds in its session. |
| `LibTmux.Window.Layout` | Gets the layout string captured with this handle. |
| `LibTmux.Window.LinkedSessions` | Gets the sessions the capture found this window linked into. |
| `LibTmux.Window.Name` | Gets the window name captured with this handle. |
| `LibTmux.Window.Options` | Gets the options of this window. |
| `LibTmux.Window.Panes` | Gets the panes the capture found in this window. |
| `LibTmux.Window.RawFormatFields` | Gets the tmux fields captured when this handle materialized. |
| `LibTmux.Window.Server` | Gets the server that owns this window. |
| `LibTmux.Window.Session` | Gets the session this window was read through. |
| `LibTmux.Window.SilenceAlert` | Gets whether the window has been silent for monitor-silence seconds. |
| `LibTmux.Window.Width` | Gets the window width captured with this handle. |
| `LibTmux.Window.Zoomed` | Gets whether one of the window's panes is zoomed to fill it. |
| `LibTmux.WindowCreationResult.InitialPaneId` | Gets the initial pane identifier from the creation reply. |
| `LibTmux.WindowCreationResult.Window` | Gets the created window in the creating session's placement. |
| `LibTmux.WindowEntityKey.SessionId` | The session the window is linked into. |
| `LibTmux.WindowEntityKey.WindowId` | The linked window. |
| `LibTmux.WindowEntityKey.WindowIndex` | The index of this placement in the session. |
| `LibTmux.WindowId.Value` | Gets the nonnegative numeric value. |

## Fields

| Member | Summary |
|---|---|
| `LibTmux.ChooseTreeSort.Index` | Order by index. |
| `LibTmux.ChooseTreeSort.Name` | Order by name. |
| `LibTmux.ChooseTreeSort.Size` | Order by size. |
| `LibTmux.ChooseTreeSort.Time` | Order by activity time. |
| `LibTmux.OptionScope.Pane` | Uses pane scope. |
| `LibTmux.OptionScope.Server` | Uses server scope. |
| `LibTmux.OptionScope.Session` | Uses session scope. |
| `LibTmux.OptionScope.Window` | Uses window scope. |
| `LibTmux.PaneDirection.Above` | Places the pane above. |
| `LibTmux.PaneDirection.Below` | Places the pane below. |
| `LibTmux.PaneDirection.Left` | Places the pane to the left. |
| `LibTmux.PaneDirection.Right` | Places the pane to the right. |
| `LibTmux.PaneInputMode.Disable` | The pane ignores input. |
| `LibTmux.PaneInputMode.Enable` | The pane accepts input. |
| `LibTmux.PaneSelectDirection.Down` | The pane below. |
| `LibTmux.PaneSelectDirection.Last` | The pane that was last active. |
| `LibTmux.PaneSelectDirection.Left` | The pane to the left. |
| `LibTmux.PaneSelectDirection.Right` | The pane to the right. |
| `LibTmux.PaneSelectDirection.Up` | The pane above. |
| `LibTmux.PaneSwapDirection.Down` | The pane below. |
| `LibTmux.PaneSwapDirection.Up` | The pane above. |
| `LibTmux.PaneWaitOutcome.AlternateScreen` | An observation source could not continue across an alternate screen. |
| `LibTmux.PaneWaitOutcome.AnyOutput` | The pane printed something, and no wanted pattern was given. |
| `LibTmux.PaneWaitOutcome.Matched` | New output matched a pattern. |
| `LibTmux.PaneWaitOutcome.PaneExited` | The pane's original program exited or its pane closed. |
| `LibTmux.PaneWaitOutcome.PresentAtEntry` | A wanted pattern already matched when the wait began. |
| `LibTmux.PaneWaitOutcome.Stopped` | A stop pattern matched, including at entry. |
| `LibTmux.PaneWaitOutcome.TimedOut` | The complete time budget ran out without a match. |
| `LibTmux.PopupCloseMode.AnyExit` | Close when the command exits, however it exits. |
| `LibTmux.PopupCloseMode.SuccessfulExit` | Close only when the command exits successfully. |
| `LibTmux.PromptType.Command` | A tmux command. |
| `LibTmux.PromptType.Search` | Text to search for. |
| `LibTmux.PromptType.Target` | A target to act on. |
| `LibTmux.PromptType.WindowTarget` | A window to act on. |
| `LibTmux.PsmuxServer.SupportedBinarySha256` | Gets the exact psmux client executable SHA-256 accepted by this preview. |
| `LibTmux.PsmuxServer.SupportedCommit` | Gets the exact psmux source commit accepted by this preview. |
| `LibTmux.PsmuxServer.SupportedImplementationBanner` | Gets the exact clean implementation banner accepted by this preview. |
| `LibTmux.Query.QueryDocument.CurrentSchema` | The current wire schema identifier. |
| `LibTmux.Query.QueryDocument.CurrentVersion` | The supported wire schema version. |
| `LibTmux.Query.QueryPushdown.Auto` | Evaluate an exact leading portion in tmux and the remainder locally. |
| `LibTmux.Query.QueryPushdown.Never` | Evaluate the whole predicate locally. |
| `LibTmux.Query.QueryPushdown.Require` | Reject any predicate that cannot execute entirely in tmux. |
| `LibTmux.Query.QueryRelationCardinality.Many` | A captured collection relation. |
| `LibTmux.Query.QueryRelationCardinality.One` | A captured to-one relation. |
| `LibTmux.Query.QueryTarget.Client` | A tmux client. |
| `LibTmux.Query.QueryTarget.Pane` | A tmux pane. |
| `LibTmux.Query.QueryTarget.Session` | A tmux session. |
| `LibTmux.Query.QueryTarget.Window` | A tmux window. |
| `LibTmux.Query.QueryValueKind.Boolean` | A Boolean value. |
| `LibTmux.Query.QueryValueKind.Int64` | A signed 64-bit integer. |
| `LibTmux.Query.QueryValueKind.String` | Ordinal text. |
| `LibTmux.Query.QueryValueKind.TypedId` | An identifier tagged with its target entity kind. |
| `LibTmux.ResizeDirection.Down` | Resizes downward. |
| `LibTmux.ResizeDirection.Left` | Resizes leftward. |
| `LibTmux.ResizeDirection.Right` | Resizes rightward. |
| `LibTmux.ResizeDirection.Up` | Resizes upward. |
| `LibTmux.SelectLayoutMode.Next` | Move to the next layout. |
| `LibTmux.SelectLayoutMode.Previous` | Move to the previous layout. |
| `LibTmux.SelectLayoutMode.Spread` | Spread the panes out evenly. |
| `LibTmux.ServerGeneration.DisplayFormat` | The tmux format string that reports a generation as ProcessId:StartTime, the shape reads. |
| `LibTmux.ShowMessagesMode.Jobs` | The jobs the server is running. |
| `LibTmux.ShowMessagesMode.Messages` | The server's own message log. |
| `LibTmux.ShowMessagesMode.Terminals` | What the server knows about attached terminals. |
| `LibTmux.SnapshotDepth.Panes` | Sessions, windows, and their panes were captured. |
| `LibTmux.SnapshotDepth.Server` | Only the server itself was captured. |
| `LibTmux.SnapshotDepth.Sessions` | Sessions were captured, but not their windows. |
| `LibTmux.SnapshotDepth.Windows` | Sessions and their windows were captured. |
| `LibTmux.TmuxColorMode.Colors256` | Requests 256-color mode. |
| `LibTmux.TmuxColorMode.Default` | Uses tmux's default color behavior. |
| `LibTmux.TmuxColorMode.TrueColor` | Requests RGB true-color mode. |
| `LibTmux.TmuxDiagnostics.ActivitySourceName` | The activity source name each tmux process a handle runs is traced under. |
| `LibTmux.TmuxDiagnostics.CommandDurationInstrumentName` | The histogram recording how long each tmux command took, in seconds. |
| `LibTmux.TmuxDiagnostics.MeterName` | The meter name each tmux process a handle runs is measured under. |
| `LibTmux.TmuxDispatchState.Dispatched` | tmux ran the command and answered. The failure is tmux refusing or reporting an error, not the command going missing, so any side effect it had before failing has already happened. |
| `LibTmux.TmuxDispatchState.NotDispatched` | The command never reached tmux, so nothing was done and a retry repeats nothing. This is the only state in which retrying is unconditionally safe. |
| `LibTmux.TmuxDispatchState.Unknown` | Whether tmux acted on the command cannot be determined. Treat a retry as capable of repeating whatever the command does. |
| `LibTmux.TmuxOptionState.Absent` | tmux named the option but gave it no value. |
| `LibTmux.TmuxOptionState.Off` | tmux reported the flag value off. |
| `LibTmux.TmuxOptionState.On` | tmux reported the flag value on. |
| `LibTmux.TmuxOptionState.Value` | tmux reported a value that is neither on nor off. |
| `LibTmux.TmuxTransportMode.Automatic` | Uses a shared background control client on tmux 3.7 or newer unless LIBTMUX_CONTROL_TRANSPORT=0 disables it, and runs one process per command otherwise. |
| `LibTmux.TmuxTransportMode.Process` | Runs every one-shot command in its own tmux process without attaching a shared control client. |
| `LibTmux.TmuxWaitMode.Lock` | Take the channel's lock, blocking until it is free. |
| `LibTmux.TmuxWaitMode.Signal` | Release everything waiting on the channel. |
| `LibTmux.TmuxWaitMode.Unlock` | Release the channel's lock. |
| `LibTmux.TmuxWaitMode.Wait` | Block until the channel is signalled. |
| `LibTmux.WindowDirection.After` | Places the window after the target. |
| `LibTmux.WindowDirection.Before` | Places the window before the target. |
| `LibTmux.WindowResizeMode.Expand` | Size the window to its largest client. |
| `LibTmux.WindowResizeMode.Shrink` | Size the window to its smallest client. |
| `LibTmux.WindowRotationDirection.Down` | Rotate panes towards the bottom of the window. |
| `LibTmux.WindowRotationDirection.Up` | Rotate panes towards the top of the window. |
