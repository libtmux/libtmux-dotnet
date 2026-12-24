namespace LibTmux.FSharp

open System.Collections.Generic
open System.Threading
open System.Threading.Tasks
open LibTmux
open LibTmux.Query

/// <summary>Describes a validated portable predicate over one entity type.</summary>
[<Sealed>]
type Filter<'T>

/// <summary>Identifies a supported scalar field and its query constant type.</summary>
[<Sealed>]
type Field<'T, 'Value>

/// <summary>Identifies a supported captured relation between two entity types.</summary>
[<Sealed>]
type Relation<'Parent, 'Child>

/// <summary>Constructs portable predicates without reflection.</summary>
/// <remarks>
/// <para>
/// String operations compare ordinally; the <c>IgnoreCase</c> forms use ordinal
/// case-insensitive comparison. tmux evaluates the case-sensitive string,
/// equality, flag, identifier and count operations itself when a listing
/// pushes the filter down; every result is rechecked with these semantics.
/// </para>
/// </remarks>
[<RequireQualifiedAccess>]
module Filter =
    /// <summary>Matches a field equal to a constant.</summary>
    val eq: value: 'Value -> field: Field<'T, 'Value> -> Filter<'T>

    /// <summary>Matches a field not equal to a constant.</summary>
    val ne: value: 'Value -> field: Field<'T, 'Value> -> Filter<'T>

    /// <summary>Matches a string equal to a constant ignoring case.</summary>
    val eqIgnoreCase: value: string -> field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches a captured null string without treating an uncaptured field as absent.</summary>
    val isNull: field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches an option field with no value (such as a running pane's <c>deadStatus</c>).</summary>
    val isNone: field: Field<'T, 'Value option> -> Filter<'T>

    /// <summary>Matches an option field that carries a value (such as a dead pane's <c>deadStatus</c>).</summary>
    val isSome: field: Field<'T, 'Value option> -> Filter<'T>

    /// <summary>Matches a string prefix.</summary>
    val startsWith: prefix: string -> field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches a string prefix ignoring case.</summary>
    val startsWithIgnoreCase: prefix: string -> field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches a string suffix.</summary>
    val endsWith: suffix: string -> field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches a string suffix ignoring case.</summary>
    val endsWithIgnoreCase: suffix: string -> field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches a string containing a substring.</summary>
    val contains: text: string -> field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches a string containing a substring ignoring case.</summary>
    val containsIgnoreCase: text: string -> field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches a string against a culture-invariant .NET regular expression.</summary>
    /// <remarks>The pattern is unanchored, as <c>Regex.IsMatch</c> is; one match may run for one second.</remarks>
    /// <exception cref="T:LibTmux.UnsupportedQueryExpressionException">The pattern is invalid or longer than 1024 characters.</exception>
    val matches: pattern: string -> field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches a string against a culture-invariant .NET regular expression ignoring case.</summary>
    /// <exception cref="T:LibTmux.UnsupportedQueryExpressionException">The pattern is invalid or longer than 1024 characters.</exception>
    val matchesIgnoreCase: pattern: string -> field: Field<'T, string> -> Filter<'T>

    /// <summary>Matches a count below a constant.</summary>
    val lt: value: int -> field: Field<'T, int> -> Filter<'T>

    /// <summary>Matches a count at most a constant.</summary>
    val le: value: int -> field: Field<'T, int> -> Filter<'T>

    /// <summary>Matches a count above a constant.</summary>
    val gt: value: int -> field: Field<'T, int> -> Filter<'T>

    /// <summary>Matches a count at least a constant.</summary>
    val ge: value: int -> field: Field<'T, int> -> Filter<'T>

    /// <summary>Matches any constant in a list; an empty list matches nothing.</summary>
    val oneOf: values: 'Value list -> field: Field<'T, 'Value> -> Filter<'T>

    /// <summary>Matches no constant in a list; an empty list matches everything.</summary>
    val notOneOf: values: 'Value list -> field: Field<'T, 'Value> -> Filter<'T>

    /// <summary>Requires every predicate in order; an empty list matches everything.</summary>
    val allOf: filters: Filter<'T> list -> Filter<'T>

    /// <summary>Requires at least one predicate in order; an empty list matches nothing.</summary>
    val anyOf: filters: Filter<'T> list -> Filter<'T>

    /// <summary>Negates a portable predicate.</summary>
    val negate: filter: Filter<'T> -> Filter<'T>

    /// <summary>Requires a matching child, returning false for an empty captured relation.</summary>
    val any: relation: Relation<'Parent, 'Child> -> predicate: Filter<'Child> -> Filter<'Parent>

    /// <summary>Requires every child to match, returning true for an empty captured relation.</summary>
    val all: relation: Relation<'Parent, 'Child> -> predicate: Filter<'Child> -> Filter<'Parent>

    /// <summary>Requires no matching child, returning true for an empty captured relation.</summary>
    val none: relation: Relation<'Parent, 'Child> -> predicate: Filter<'Child> -> Filter<'Parent>

    /// <summary>Returns the core document validated when the filter was constructed.</summary>
    val toDocument: filter: Filter<'T> -> QueryDocument

    /// <summary>Returns a predicate compiled once for native lazy filtering.</summary>
    val toPredicate: filter: Filter<'T> -> ('T -> bool)

/// <summary>Describes text tmux searches for on a pane's visible rows.</summary>
/// <remarks>
/// tmux evaluates the search itself, as <c>find-window -C</c> does: it reads
/// only the rows on screen, with trailing spaces removed. To search history,
/// capture the pane and filter its lines.
/// </remarks>
[<RequireQualifiedAccess>]
type ScreenSearch =
    /// <summary>Matches literal text.</summary>
    | Text of text: string
    /// <summary>Matches literal text ignoring case.</summary>
    | TextIgnoringCase of text: string
    /// <summary>Matches a POSIX extended regular expression, which tmux evaluates.</summary>
    | PosixRegex of pattern: string
    /// <summary>Matches a POSIX extended regular expression ignoring case.</summary>
    | PosixRegexIgnoringCase of pattern: string

    /// <summary>Returns <c>"text: ..."</c>, <c>"text (ignore case): ..."</c>, <c>"regex: ..."</c>, or <c>"regex (ignore case): ..."</c>.</summary>
    override ToString: unit -> string

module internal ScreenSearch =
    val toCore: search: ScreenSearch -> PaneScreenSearch

/// <summary>Describes a tmux listing: a scope, filters and text panes must show.</summary>
/// <remarks>
/// Building a query reads nothing; each run reads tmux again. tmux narrows the
/// listing with its own filter where it can evaluate one exactly, and every
/// row is then checked against the portable filters.
/// </remarks>
[<Sealed>]
type Query<'T> =
    static member internal Create:
        server: LibTmux.Server *
        target: QueryTarget *
        session: SessionId option *
        window: WindowId option *
        ?windowIndex: int ->
            Query<'T>

/// <summary>Narrows and runs tmux queries, and filters captured objects locally.</summary>
[<RequireQualifiedAccess>]
module Query =
    /// <summary>Adds a portable filter every result satisfies.</summary>
    val where: filter: Filter<'T> -> query: Query<'T> -> Query<'T>

    /// <summary>Adds a raw tmux filter, which tmux evaluates and nothing rechecks.</summary>
    /// <remarks>A malformed or unknown token makes tmux keep no rows rather than report an error.</remarks>
    val whereUnsafe: filter: UnsafeTmuxFilter -> query: Query<'T> -> Query<'T>

    /// <summary>Keeps panes whose visible rows show the searched text.</summary>
    val showing: search: ScreenSearch -> query: Query<LibTmux.Pane> -> Query<LibTmux.Pane>

    /// <summary>Reads the matching objects in tmux's listing order.</summary>
    /// <remarks>A filter over a relation reads a snapshot of only the sessions that can match.</remarks>
    /// <exception cref="T:LibTmux.TmuxVersionTooLowException">A raw client filter needs tmux 3.4; catch TmuxUnsupportedOnReleaseException for any release refusal.</exception>
    val list: cancellationToken: CancellationToken -> query: Query<'T> -> Task<IReadOnlyList<'T>>

    /// <summary>Reads the sole match, or why there is not exactly one.</summary>
    /// <remarks>Direct matching on <c>Result&lt;_, CardinalityError&gt;</c> publishes cleanly under NativeAOT with <c>FSharp.Core 11.0.102</c> (avoid reflective <c>%A</c>/<c>printf</c> formatting).</remarks>
    /// <exception cref="T:LibTmux.TmuxVersionTooLowException">A raw client filter needs tmux 3.4; catch TmuxUnsupportedOnReleaseException for any release refusal.</exception>
    val exactlyOne: cancellationToken: CancellationToken -> query: Query<'T> -> Task<Result<'T, CardinalityError>>

    /// <summary>Reads the sole match, or None when there are none or several.</summary>
    /// <remarks>
    /// As FSharp.Core's <c>Seq.tryExactlyOne</c>, None does not say nothing
    /// matched. To find an object or create it when absent, use <c>atMostOne</c>.
    /// </remarks>
    /// <exception cref="T:LibTmux.TmuxVersionTooLowException">A raw client filter needs tmux 3.4; catch TmuxUnsupportedOnReleaseException for any release refusal.</exception>
    val tryExactlyOne: cancellationToken: CancellationToken -> query: Query<'T> -> Task<'T option>

    /// <summary>Reads the sole match, or None when nothing matches; several matches raise.</summary>
    /// <remarks>
    /// None means tmux reported no match, so it suits finding an object or
    /// creating it when absent. Prefer this over <c>exactlyOne</c> when option
    /// semantics are wanted; direct matching on <c>Result&lt;_, CardinalityError&gt;</c>
    /// also publishes cleanly under NativeAOT with <c>FSharp.Core 11.0.102</c>
    /// (avoid reflective <c>%A</c>/<c>printf</c> formatting).
    /// </remarks>
    /// <exception cref="T:System.InvalidOperationException">tmux reported more than one match.</exception>
    /// <exception cref="T:LibTmux.TmuxVersionTooLowException">A raw client filter needs tmux 3.4; catch TmuxUnsupportedOnReleaseException for any release refusal.</exception>
    val atMostOne: cancellationToken: CancellationToken -> query: Query<'T> -> Task<'T option>

    /// <summary>Filters captured objects locally, preserving input order and multiplicity.</summary>
    val matching: filter: Filter<'T> -> source: seq<'T> -> IReadOnlyList<'T>

/// <summary>Provides supported session fields and relations for portable filters.</summary>
[<RequireQualifiedAccess>]
module SessionFields =
    /// <summary>Identifies the session name.</summary>
    val name: Field<LibTmux.Session, string>
    /// <summary>Identifies the typed session ID.</summary>
    val id: Field<LibTmux.Session, SessionId>
    /// <summary>Identifies whether the captured session has attached clients.</summary>
    val attached: Field<LibTmux.Session, bool>
    /// <summary>Identifies the number of windows linked into the session.</summary>
    val windowCount: Field<LibTmux.Session, int>
    /// <summary>Identifies captured window placements within the session.</summary>
    val windows: Relation<LibTmux.Session, LibTmux.Window>

/// <summary>Provides supported window fields and relations for portable filters.</summary>
[<RequireQualifiedAccess>]
module WindowFields =
    /// <summary>Identifies the window name.</summary>
    val name: Field<LibTmux.Window, string>
    /// <summary>Identifies the typed physical window ID.</summary>
    val id: Field<LibTmux.Window, WindowId>
    /// <summary>Identifies where the window sits in its session.</summary>
    val index: Field<LibTmux.Window, int>
    /// <summary>Identifies the window's width in cells.</summary>
    val width: Field<LibTmux.Window, int>
    /// <summary>Identifies the window's height in cells.</summary>
    val height: Field<LibTmux.Window, int>
    /// <summary>Identifies whether the window is the current window of the session it was read through.</summary>
    val active: Field<LibTmux.Window, bool>
    /// <summary>Identifies whether one of the window's panes is zoomed to fill it.</summary>
    val zoomed: Field<LibTmux.Window, bool>
    /// <summary>Identifies whether a bell rang in the window since it was last the current window.</summary>
    val bellAlert: Field<LibTmux.Window, bool>
    /// <summary>Identifies whether the window printed since it was last the current window, while monitor-activity is on.</summary>
    val activityAlert: Field<LibTmux.Window, bool>
    /// <summary>Identifies whether the window has been silent for monitor-silence seconds.</summary>
    val silenceAlert: Field<LibTmux.Window, bool>
    /// <summary>Identifies the window's layout string, as <c>select-layout</c> takes it.</summary>
    val layout: Field<LibTmux.Window, string>
    /// <summary>Identifies the window's flags as its status line shows them, such as <c>*</c> for the current window; empty for none.</summary>
    val flags: Field<LibTmux.Window, string>
    /// <summary>Identifies the number of panes in the window.</summary>
    val paneCount: Field<LibTmux.Window, int>
    /// <summary>Identifies panes captured through this window placement.</summary>
    val panes: Relation<LibTmux.Window, LibTmux.Pane>

/// <summary>Provides supported pane fields for portable filters.</summary>
[<RequireQualifiedAccess>]
module PaneFields =
    /// <summary>Identifies the captured command, including a captured unavailable value.</summary>
    val currentCommand: Field<LibTmux.Pane, string>
    /// <summary>Identifies the typed pane ID.</summary>
    val id: Field<LibTmux.Pane, PaneId>
    /// <summary>Identifies the pane's position in its window.</summary>
    val index: Field<LibTmux.Pane, int>
    /// <summary>Identifies the pane's title, which a program running in it can set.</summary>
    val title: Field<LibTmux.Pane, string>
    /// <summary>Identifies the pane's working directory, as the text tmux reported.</summary>
    val currentPath: Field<LibTmux.Pane, string>
    /// <summary>Identifies the pane's width in cells.</summary>
    val width: Field<LibTmux.Pane, int>
    /// <summary>Identifies the pane's height in cells.</summary>
    val height: Field<LibTmux.Pane, int>
    /// <summary>Identifies the column of the pane's left edge in its window.</summary>
    val left: Field<LibTmux.Pane, int>
    /// <summary>Identifies the row of the pane's top edge in its window.</summary>
    val top: Field<LibTmux.Pane, int>
    /// <summary>Identifies whether the pane touches the top of its window.</summary>
    val atTop: Field<LibTmux.Pane, bool>
    /// <summary>Identifies whether the pane touches the bottom of its window.</summary>
    val atBottom: Field<LibTmux.Pane, bool>
    /// <summary>Identifies whether the pane touches the left of its window.</summary>
    val atLeft: Field<LibTmux.Pane, bool>
    /// <summary>Identifies whether the pane touches the right of its window.</summary>
    val atRight: Field<LibTmux.Pane, bool>
    /// <summary>Identifies whether the pane is its window's active pane.</summary>
    val active: Field<LibTmux.Pane, bool>
    /// <summary>Identifies whether the pane's program has exited while the pane remains.</summary>
    val dead: Field<LibTmux.Pane, bool>
    /// <summary>Identifies whether the pane is in a mode, such as copy mode.</summary>
    val inMode: Field<LibTmux.Pane, bool>
    /// <summary>Identifies the process ID of the program the pane started.</summary>
    val processId: Field<LibTmux.Pane, int>
    /// <summary>Identifies whether keys typed into the pane go to every synchronized pane in its window.</summary>
    val synchronized: Field<LibTmux.Pane, bool>
    /// <summary>Identifies how many lines have scrolled into the pane's history.</summary>
    val historySize: Field<LibTmux.Pane, int>
    /// <summary>Identifies the exit status of a dead pane's program; None while it runs, or when a signal ended it.</summary>
    /// <remarks>Use <c>Filter.isNone</c> / <c>Filter.isSome</c> for presence, or <c>Filter.eq</c> / <c>Filter.ne</c> with <c>Some</c>; <c>Filter.ne (Some 0)</c> also keeps panes still running.</remarks>
    val deadStatus: Field<LibTmux.Pane, int option>
    /// <summary>Identifies the terminal device the pane's program reads and writes, such as <c>/dev/pts/3</c>.</summary>
    val tty: Field<LibTmux.Pane, string>
    /// <summary>Identifies the command the pane started, quoted as tmux prints it; empty for the default shell.</summary>
    val startCommand: Field<LibTmux.Pane, string>

/// <summary>Provides supported client fields for portable filters.</summary>
[<RequireQualifiedAccess>]
module ClientFields =
    /// <summary>Identifies the client name.</summary>
    val name: Field<LibTmux.Client, string>
    /// <summary>Identifies whether the captured client uses control mode.</summary>
    val controlMode: Field<LibTmux.Client, bool>
