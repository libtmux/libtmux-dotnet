## Pane module

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Reads captured pane fields and starts explicit pane operations.

<p class='fsdocs-para'>
 Each function takes the pane it acts on last. One that runs a tmux command
 also takes the cancellation token first and returns a <code>Task</code>. The pane
 is the core <code>LibTmux.Pane</code> handle, which is immutable and safe to share,
 and a function that changes it returns a handle carrying the state
 afterwards.
 </p><p class='fsdocs-para'><b>What is on here</b></p><p class='fsdocs-para'>
 A tmux pane has a good many members, but this module covers the part an F#
 caller reaches first. The rest lives on the core handle. The members fall
 into a few groups:
 </p><p class='fsdocs-para'><b>Reading what the pane holds.</b> The working directory and command name
 are read from the capture and keep an empty string, and throw
 IncompleteSnapshotException when the field was not
 captured. Capturing the contents asks tmux, and reading since a position
 returns only what the pane printed after it, with <code>LinesMissed</code> when
 scrollback dropped output first. Finding text on screen searches only the
 rows tmux shows, counted from 1.
 </p><ul><li><description>Captured: <see cref="M:LibTmux.FSharp.Pane.currentPath" />,
 <see cref="M:LibTmux.FSharp.Pane.currentCommand" /></description></li><li><description>Contents: <see cref="M:LibTmux.FSharp.Pane.capture" />,
 <see cref="M:LibTmux.FSharp.Pane.readSince" />,
 <see cref="M:LibTmux.FSharp.Pane.findOnScreen" /></description></li></ul><p class='fsdocs-para'><b>Sending input.</b> Text is typed literally, with or without Enter, and a
 key is pressed with a typed <code>Key</code> value (<code>Enter</code>, <code>Ctrl</code>,
 <code>Alt</code>, <code>F 1</code>..<code>F 12</code>, <code>Named</code>) validated before dispatch.
 Cancellation can occur after dispatch and does not undo what was sent.
 A line whose text was sent but whose Enter failed must not be sent again.
 </p><ul><li><description>Text: <see cref="M:LibTmux.FSharp.Pane.sendLine" />,
 <see cref="M:LibTmux.FSharp.Pane.sendText" /></description></li><li><description>Keys: <see cref="M:LibTmux.FSharp.Pane.pressKey" />,
 <see cref="M:LibTmux.FSharp.Pane.sendKeys" /></description></li></ul><p class='fsdocs-para'><b>Waiting.</b> A wait sleeps on the pane&#39;s own output from tmux 3.7 and
 polls on earlier releases, and returns the outcome <code>TimedOut</code> when time
 runs out, where only <code>Mirror.waitUntil</code> raises. Text already on screen
 ends a wait at once.
 Sending and then waiting counts only output after the keys and discounts the
 shell&#39;s echo of literal text, so it does not match the typed line itself.
 A wait throws TmuxPaneException when the pane&#39;s
 program had already exited, and
 TmuxObjectNotFoundException when tmux no longer has
 the pane.
 </p><ul><li><description>Wait: <see cref="M:LibTmux.FSharp.Pane.waitForText" />,
 <see cref="M:LibTmux.FSharp.Pane.waitFor" />,
 <see cref="M:LibTmux.FSharp.Pane.waitUntil" /></description></li><li><description>Send, then wait: <see cref="M:LibTmux.FSharp.Pane.sendAndWait" />,
 <see cref="M:LibTmux.FSharp.Pane.sendAndWaitFor" /></description></li></ul><p class='fsdocs-para'><b>Running a command.</b> Run a shell command and wait for its exit status
 and output. The pane must sit at a POSIX shell prompt, a command still
 running at the timeout keeps running and the result reports
 <code>TimedOut</code>, and one that was sent but could not be observed fails as
 <code>MayHaveRun</code>, so inspect the pane before a retry.
 </p><p class='fsdocs-para'><a href="../reference/libtmux-fsharp-pane.md#run">Pane.run</a></p><p class='fsdocs-para'><b>Splitting and arranging.</b> Splitting takes the core request, which
 carries every split-window option, and cancellation can leave the split
 applied, so do not retry automatically.
 </p><ul><li><description>Split: <see cref="M:LibTmux.FSharp.Pane.split" /></description></li><li><description>Arrange: <see cref="M:LibTmux.FSharp.Pane.resize" />,
 <see cref="M:LibTmux.FSharp.Pane.swap" />,
 <see cref="M:LibTmux.FSharp.Pane.select" /></description></li><li><description>Title: <see cref="M:LibTmux.FSharp.Pane.setTitle" /></description></li></ul><p class='fsdocs-para'><b>Restarting and ending.</b> Respawning starts the pane&#39;s program again, and
 tmux refuses a pane whose program is still running unless
 <code>KillExistingProcess</code> is set. Killing takes the program in the pane with
 it, and leaves off the core&#39;s <code>allExcept</code>. Clearing history leaves what
 the screen shows.
 </p><p class='fsdocs-para'><a href="../reference/libtmux-fsharp-pane.md#respawn">Pane.respawn</a>,
 <a href="../reference/libtmux-fsharp-pane.md#kill">Pane.kill</a>,
 <a href="../reference/libtmux-fsharp-pane.md#clearHistory">Pane.clearHistory</a></p><p class='fsdocs-para'>
 The rest of a pane is on the core <code>LibTmux.Pane</code>, which F# calls like any
 .NET type: the pane&#39;s options and hooks, copy mode, pasting, and the raw
 command through <code>ExecuteCommandAsync</code>.
 </p>

### Functions and values

<a name="capture"></a>

#### <code><span>Pane.capture&#32;<span>cancellationToken&#32;request&#32;pane</span></span></code>

Captures pane contents using the supplied core request.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**request**: <code>CapturePaneRequest</code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;<span><a href="https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1">IReadOnlyList</a>&lt;string&gt;</span>&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L293)

<a name="captureVisible"></a>

#### <code><span>Pane.captureVisible&#32;<span>cancellationToken&#32;pane</span></span></code>

Captures the rows currently visible on the pane's screen.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;<span><a href="https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1">IReadOnlyList</a>&lt;string&gt;</span>&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L296)

<a name="clearHistory"></a>

#### <code><span>Pane.clearHistory&#32;<span>cancellationToken&#32;pane</span></span></code>

Clears the pane's scrollback history; what the screen shows stays.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**pane**: <code>Pane</code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L396)

<a name="currentCommand"></a>

#### <code><span>Pane.currentCommand&#32;<span>pane</span></span></code>

Reads the captured command name, preserving an empty string.

**Parameters:**

**pane**: <code>Pane</code>

Returns: <code><span>string&#32;option</span></code>

`IncompleteSnapshotException` The command field was not captured.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L291)

<a name="currentPath"></a>

#### <code><span>Pane.currentPath&#32;<span>pane</span></span></code>

Reads the captured working directory, preserving an empty string.

**Parameters:**

**pane**: <code>Pane</code>

Returns: <code><span>string&#32;option</span></code>

`IncompleteSnapshotException` The path field was not captured.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L290)

<a name="findOnScreen"></a>

#### <code><span>Pane.findOnScreen&#32;<span>cancellationToken&#32;search&#32;pane</span></span></code>

Returns the first visible row showing the text, counted from 1, or None.

tmux searches only the rows on screen. Capture the history and filter its lines to search further back.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**search**: <code><a href="../reference/libtmux-fsharp-screensearch.md">ScreenSearch</a></code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;<span>int&#32;option</span>&gt;</span></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) The text cannot be written as a tmux format.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L302)

<a name="kill"></a>

#### <code><span>Pane.kill&#32;<span>cancellationToken&#32;pane</span></span></code>

Kills the pane and the program in it.

The core&#39;s <code>Pane.KillAsync</code> without <code>allExcept</code>.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**pane**: <code>Pane</code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L367)

<a name="pressKey"></a>

#### <code><span>Pane.pressKey&#32;<span>cancellationToken&#32;key&#32;pane</span></span></code>

Presses one typed tmux key.

Validates modifier characters (no whitespace or control characters), function-key range (<code>F1</code>–<code>F12</code>), and non-blank <code>Key.Named</code> values without whitespace or control characters before dispatch. Cancellation can occur after dispatch; it does not undo the key.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**key**: <code><a href="../reference/libtmux-fsharp-key.md">Key</a></code>

**pane**: <code>Pane</code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) A modifier character is whitespace or a control character, or a named key is blank or contains whitespace or control characters.

[ArgumentOutOfRangeException](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) A function key number is outside <code>1..12</code>.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L350)

<a name="readSince"></a>

#### <code><span>Pane.readSince&#32;<span>cancellationToken&#32;position&#32;pane</span></span></code>

Reads what the pane printed since a position, and where this read finished.

The core&#39;s <code>Pane.ReadOutputSinceAsync</code>. Start with <code>None</code>, which returns no lines and a
 position; pass each result&#39;s <code>Position</code> to the next read. <code>LinesMissed</code> says scrollback
 dropped output first. This is the MCP server&#39;s <code>capture_since</code>.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**position**: <code><span>PaneOutputPosition&#32;option</span></code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;PaneOutputSince&gt;</span></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) The position came from another pane.

`TmuxPaneException` The pane runs a different program than when the position was taken, or a read without a position found its program exited.

`TmuxObjectNotFoundException`tmux no longer has the pane.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L299)

<a name="resize"></a>

#### <code><span>Pane.resize&#32;<span>cancellationToken&#32;request&#32;pane</span></span></code>

Resizes the pane as the request says, and returns a handle carrying the state afterwards.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**request**: <code>ResizePaneRequest</code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;Pane&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L373)

<a name="resizeTo"></a>

#### <code><span>Pane.resizeTo&#32;<span>cancellationToken&#32;width&#32;height&#32;pane</span></span></code>

Resizes the pane to explicit width and/or height using <code>PaneSize</code> and returns a refreshed handle.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**width**: <code><span><a href="../reference/libtmux-fsharp-panesize.md">PaneSize</a>&#32;option</span></code>

**height**: <code><span><a href="../reference/libtmux-fsharp-panesize.md">PaneSize</a>&#32;option</span></code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;Pane&gt;</span></code>

[ArgumentOutOfRangeException](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) A cell count is less than 1 or a percentage is outside <code>1..100</code>.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L376)

<a name="respawn"></a>

#### <code><span>Pane.respawn&#32;<span>cancellationToken&#32;request&#32;pane</span></span></code>

Starts the pane&#39;s program again as the request says.

The core&#39;s <code>Pane.RespawnAsync</code>. tmux refuses a pane whose program is still running unless
 <code>KillExistingProcess</code> is set, which kills that program first.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**request**: <code>RespawnRequest</code>

**pane**: <code>Pane</code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L393)

<a name="run"></a>

#### <code><span>Pane.run&#32;<span>cancellationToken&#32;timeout&#32;command&#32;pane</span></span></code>

Runs a shell command in the pane and waits for its exit status and output.

The pane must sit at a POSIX shell prompt. A command still running at
 the timeout keeps running; the result reports <code>TimedOut</code>. A command
 that prints more than scrollback holds reports <code>LinesMissed</code>, and its
 <code>Output</code> is then what the pane still showed.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**timeout**: <code><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a></code>

**command**: <code>string</code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;PaneRunResult&gt;</span></code>

`TmuxVersionTooLowException` The server is older than tmux 3.4, which lacks exact named buffer deletion.

`TmuxPaneException` The pane is in a mode, not running a POSIX shell, or its program has exited; or it changed during every read before the command was sent.

`TmuxObjectNotFoundException`tmux no longer has the pane.

`LibTmuxException` The command was sent and the run was cancelled or could not be observed; <code>TmuxFailure.MayHaveRun</code> matches it, and the pane needs inspecting before a retry.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L339)

<a name="select"></a>

#### <code><span>Pane.select&#32;<span>cancellationToken&#32;pane</span></span></code>

Makes the pane its window&#39;s active pane, and returns a handle carrying the state afterwards.

The core&#39;s <code>Pane.SelectAsync</code> without a request; pass one to it to move by direction or keep the window&#39;s last pane.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;Pane&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L364)

<a name="sendAndWait"></a>

#### <code><span>Pane.sendAndWait&#32;<span>cancellationToken&#32;timeout&#32;line&#32;text&#32;pane</span></span></code>

Types a line, presses Enter, and waits for a later line to contain the text.

The screen before the line is typed never ends the wait, and the
 shell&#39;s echo of the line is discounted: waiting for <code>done</code> after
 typing <code>echo done</code> waits for the command&#39;s output. Prefer this to
 <code>sendKeys</code> followed by <code>waitForText</code>, which can match the
 typed line itself.
 Running out of time returns the outcome <code>TimedOut</code>; only <code>Mirror.waitUntil</code> raises instead.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**timeout**: <code><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a></code>

**line**: <code>string</code>

**text**: <code>string</code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;PaneWaitResult&gt;</span></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) The text is empty or spans lines.

`TmuxPaneException` The pane&#39;s program had already exited, or the pane changed during every read until the timeout, so nothing was sent.

`TmuxObjectNotFoundException`tmux no longer has the pane.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L314)

<a name="sendAndWaitFor"></a>

#### <code><span>Pane.sendAndWaitFor&#32;<span>cancellationToken&#32;keys&#32;request&#32;pane</span></span></code>

Sends keys as the request describes, then waits as the wait request describes.

As <code>sendAndWait</code>: only output after the keys counts, and literal
 text is discounted from it. Key names are not.
 Running out of time returns the outcome <code>TimedOut</code>; only <code>Mirror.waitUntil</code> raises instead.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**keys**: <code>SendKeysRequest</code>

**request**: <code>PaneWaitRequest</code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;PaneWaitResult&gt;</span></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) The wait names no pattern.

`TmuxPaneException` The pane&#39;s program had already exited, or the pane changed during every read until the timeout, so nothing was sent.

`TmuxObjectNotFoundException`tmux no longer has the pane.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L323)

<a name="sendEnter"></a>

#### <code><span>Pane.sendEnter&#32;<span>cancellationToken&#32;pane</span></span></code>

Presses Enter in the pane and returns a refreshed handle.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;Pane&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L348)

<a name="sendKeys"></a>

#### <code><span>Pane.sendKeys&#32;<span>cancellationToken&#32;request&#32;pane</span></span></code>

Sends text or key names according to the request&#39;s literal and Enter settings.

Cancellation can occur after dispatch; it does not undo sent keys.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**request**: <code>SendKeysRequest</code>

**pane**: <code>Pane</code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L354)

<a name="sendLine"></a>

#### <code><span>Pane.sendLine&#32;<span>cancellationToken&#32;line&#32;pane</span></span></code>

Types a line into the pane as literal text, then presses Enter.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**line**: <code>string</code>

**pane**: <code>Pane</code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) The line contains NUL.

`LibTmuxException` The text was sent but Enter failed; whether tmux pressed it is unknown, so do not send the line again.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L342)

<a name="sendText"></a>

#### <code><span>Pane.sendText&#32;<span>cancellationToken&#32;text&#32;pane</span></span></code>

Types text into the pane literally, without pressing Enter.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**text**: <code>string</code>

**pane**: <code>Pane</code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) The text contains NUL.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L345)

<a name="setTitle"></a>

#### <code><span>Pane.setTitle&#32;<span>cancellationToken&#32;title&#32;pane</span></span></code>

Sets the pane's title and returns a handle carrying it.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**title**: <code>string</code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;Pane&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L370)

<a name="split"></a>

#### <code><span>Pane.split&#32;<span>cancellationToken&#32;request&#32;pane</span></span></code>

Splits the pane and returns the new pane handle.

Full-flag operations (<code>Pane.split</code>, <code>Pane.resize</code>, <code>Pane.swap</code>,
 <code>Pane.respawn</code>, <code>Pane.sendKeys</code>, <code>Pane.waitFor</code>, and
 <code>Pane.sendAndWaitFor</code>) intentionally accept core request records as
 escape hatches rather than duplicating multi-field DTOs. Cancellation can
 leave the split applied; do not retry automatically.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**request**: <code>SplitPaneRequest</code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;Pane&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L357)

<a name="splitWith"></a>

#### <code><span>Pane.splitWith&#32;<span>cancellationToken&#32;spec&#32;pane</span></span></code>

Splits the pane using a <code>SplitSpec</code> and returns the new pane handle.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**spec**: <code><a href="../reference/libtmux-fsharp-splitspec.md">SplitSpec</a></code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;Pane&gt;</span></code>

[ArgumentOutOfRangeException](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) The split size is out of range.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L360)

<a name="swap"></a>

#### <code><span>Pane.swap&#32;<span>cancellationToken&#32;request&#32;pane</span></span></code>

Swaps the pane with another, as the request names it.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**request**: <code>SwapPaneRequest</code>

**pane**: <code>Pane</code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L390)

<a name="waitFor"></a>

#### <code><span>Pane.waitFor&#32;<span>cancellationToken&#32;request&#32;pane</span></span></code>

Waits as the request describes: patterns, stop patterns, or any output.

Running out of time returns the outcome <code>TimedOut</code>; only <code>Mirror.waitUntil</code> raises instead.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**request**: <code>PaneWaitRequest</code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;PaneWaitResult&gt;</span></code>

`TmuxPaneException` The pane&#39;s program had already exited.

`TmuxObjectNotFoundException`tmux no longer has the pane.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L311)

<a name="waitForText"></a>

#### <code><span>Pane.waitForText&#32;<span>cancellationToken&#32;timeout&#32;text&#32;pane</span></span></code>

Waits for a line the pane prints to contain the text.

Text already on screen ends the wait at once as <code>PresentAtEntry</code>.
 The wait sleeps on the pane&#39;s own output from tmux 3.7 and polls on
 earlier releases, and ends early when the pane&#39;s program exits or a
 full-screen program starts.
 Running out of time returns the outcome <code>TimedOut</code>; only <code>Mirror.waitUntil</code> raises instead.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**timeout**: <code><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a></code>

**text**: <code>string</code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;PaneWaitResult&gt;</span></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) The text is empty or spans lines.

`TmuxPaneException` The pane&#39;s program had already exited.

`TmuxObjectNotFoundException`tmux no longer has the pane.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L308)

<a name="waitUntil"></a>

#### <code><span>Pane.waitUntil&#32;<span>cancellationToken&#32;timeout&#32;condition&#32;pane</span></span></code>

Waits until a condition holds over the rows the pane shows, top to bottom.

The condition sees the whole screen each time the pane prints or changes state.
 Running out of time returns the outcome <code>TimedOut</code>; only <code>Mirror.waitUntil</code> raises instead.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**timeout**: <code><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a></code>

**condition**: <code><span><span><a href="https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1">IReadOnlyList</a>&lt;string&gt;</span>&#32;->&#32;bool</span></code>

**pane**: <code>Pane</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;PaneWaitResult&gt;</span></code>

`TmuxPaneException` The pane&#39;s program had already exited.

`TmuxObjectNotFoundException`tmux no longer has the pane.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L331)
