using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace LibTmux;

/// <summary>A parsed control-mode notification emitted by tmux.</summary>
/// <remarks>
/// Obtain an instance via <see cref="TmuxNotificationEvent.TryParse(out TmuxNotification?)" />.
/// Unrecognized or malformed notifications remain on <see cref="TmuxNotificationEvent" />
/// without faulting the control-mode stream.
/// </remarks>
public abstract record TmuxNotification;

/// <summary>A pane entered or left a mode (<c>%pane-mode-changed</c>).</summary>
/// <param name="PaneId">The affected pane.</param>
public sealed record TmuxPaneModeChangedNotification(PaneId PaneId) : TmuxNotification;

/// <summary>A window's active pane changed (<c>%window-pane-changed</c>).</summary>
/// <param name="WindowId">The window.</param>
/// <param name="PaneId">The new active pane.</param>
public sealed record TmuxWindowPaneChangedNotification(WindowId WindowId, PaneId PaneId) : TmuxNotification;

/// <summary>A window was added (<c>%window-add</c> or <c>%unlinked-window-add</c>).</summary>
/// <param name="WindowId">The added window.</param>
/// <param name="Linked"><see langword="true" /> for <c>window-add</c>; <see langword="false" /> for <c>unlinked-window-add</c>.</param>
public sealed record TmuxWindowAddedNotification(WindowId WindowId, bool Linked) : TmuxNotification;

/// <summary>A window was closed (<c>%window-close</c> or <c>%unlinked-window-close</c>).</summary>
/// <param name="WindowId">The closed window.</param>
/// <param name="Linked"><see langword="true" /> for <c>window-close</c>; <see langword="false" /> for <c>unlinked-window-close</c>.</param>
public sealed record TmuxWindowClosedNotification(WindowId WindowId, bool Linked) : TmuxNotification;

/// <summary>A window was renamed (<c>%window-renamed</c> or <c>%unlinked-window-renamed</c>).</summary>
/// <param name="WindowId">The renamed window.</param>
/// <param name="Name">The new window name.</param>
/// <param name="Linked"><see langword="true" /> for <c>window-renamed</c>; <see langword="false" /> for <c>unlinked-window-renamed</c>.</param>
public sealed record TmuxWindowRenamedNotification(WindowId WindowId, string Name, bool Linked) : TmuxNotification;

/// <summary>A window's layout changed (<c>%layout-change</c>).</summary>
/// <param name="WindowId">The window.</param>
/// <param name="Layout">The full window layout.</param>
/// <param name="VisibleLayout">The visible window layout.</param>
/// <param name="Flags">The raw window flags, or empty when omitted.</param>
public sealed record TmuxLayoutChangedNotification(
    WindowId WindowId,
    string Layout,
    string VisibleLayout,
    string Flags) : TmuxNotification;

/// <summary>The control client switched sessions (<c>%session-changed</c>).</summary>
/// <param name="SessionId">The newly attached session.</param>
/// <param name="Name">The session name.</param>
public sealed record TmuxSessionChangedNotification(SessionId SessionId, string Name) : TmuxNotification;

/// <summary>Another client switched sessions (<c>%client-session-changed</c>).</summary>
/// <param name="ClientName">The client name.</param>
/// <param name="SessionId">The session the client switched to.</param>
/// <param name="SessionName">The session name.</param>
public sealed record TmuxClientSessionChangedNotification(
    string ClientName,
    SessionId SessionId,
    string SessionName) : TmuxNotification;

/// <summary>A client detached (<c>%client-detached</c>).</summary>
/// <param name="ClientName">The detached client name.</param>
public sealed record TmuxClientDetachedNotification(string ClientName) : TmuxNotification;

/// <summary>A session was renamed (<c>%session-renamed</c>).</summary>
/// <param name="SessionId">The renamed session.</param>
/// <param name="Name">The new session name.</param>
public sealed record TmuxSessionRenamedNotification(SessionId SessionId, string Name) : TmuxNotification;

/// <summary>The set of sessions changed (<c>%sessions-changed</c>).</summary>
public sealed record TmuxSessionsChangedNotification() : TmuxNotification;

/// <summary>A session's active window changed (<c>%session-window-changed</c>).</summary>
/// <param name="SessionId">The session.</param>
/// <param name="WindowId">The new active window.</param>
public sealed record TmuxSessionWindowChangedNotification(SessionId SessionId, WindowId WindowId) : TmuxNotification;

/// <summary>A paste buffer changed (<c>%paste-buffer-changed</c>).</summary>
/// <param name="Name">The buffer name.</param>
public sealed record TmuxPasteBufferChangedNotification(string Name) : TmuxNotification;

/// <summary>A paste buffer was deleted (<c>%paste-buffer-deleted</c>).</summary>
/// <param name="Name">The buffer name.</param>
public sealed record TmuxPasteBufferDeletedNotification(string Name) : TmuxNotification;

/// <summary>A control-mode format subscription changed (<c>%subscription-changed</c>).</summary>
/// <param name="Name">The subscription name.</param>
/// <param name="SessionId">The session reported for the change.</param>
/// <param name="WindowId">The window identifier, or null when tmux printed <c>-</c>.</param>
/// <param name="WindowIndex">The window index, or null when tmux printed <c>-</c>.</param>
/// <param name="PaneId">The pane identifier, or null when tmux printed <c>-</c>.</param>
/// <param name="Value">The expanded format value after <c>:</c>.</param>
public sealed record TmuxSubscriptionChangedNotification(
    string Name,
    SessionId SessionId,
    WindowId? WindowId,
    int? WindowIndex,
    PaneId? PaneId,
    string Value) : TmuxNotification;

internal static class TmuxNotificationParser
{
    internal static bool TryParse(
        string name,
        IReadOnlyList<string> arguments,
        [NotNullWhen(true)] out TmuxNotification? notification)
    {
        if (string.IsNullOrEmpty(name) || arguments is null)
        {
            notification = null;
            return false;
        }

        for (int i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] is null)
            {
                notification = null;
                return false;
            }
        }

        notification = name switch
        {
            "pane-mode-changed" when arguments is [string paneText]
                && PaneId.TryParse(paneText, out PaneId pane)
                => new TmuxPaneModeChangedNotification(pane),
            "window-pane-changed" when arguments is [string windowText, string paneText]
                && WindowId.TryParse(windowText, out WindowId window)
                && PaneId.TryParse(paneText, out PaneId pane)
                => new TmuxWindowPaneChangedNotification(window, pane),
            "window-add" when arguments is [string windowText]
                && WindowId.TryParse(windowText, out WindowId window)
                => new TmuxWindowAddedNotification(window, Linked: true),
            "unlinked-window-add" when arguments is [string windowText]
                && WindowId.TryParse(windowText, out WindowId window)
                => new TmuxWindowAddedNotification(window, Linked: false),
            "window-close" when arguments is [string windowText]
                && WindowId.TryParse(windowText, out WindowId window)
                => new TmuxWindowClosedNotification(window, Linked: true),
            "unlinked-window-close" when arguments is [string windowText]
                && WindowId.TryParse(windowText, out WindowId window)
                => new TmuxWindowClosedNotification(window, Linked: false),
            "window-renamed" when arguments.Count >= 2
                && WindowId.TryParse(arguments[0], out WindowId window)
                => new TmuxWindowRenamedNotification(window, JoinFrom(arguments, 1), Linked: true),
            "unlinked-window-renamed" when arguments.Count >= 2
                && WindowId.TryParse(arguments[0], out WindowId window)
                => new TmuxWindowRenamedNotification(window, JoinFrom(arguments, 1), Linked: false),
            "layout-change" when arguments.Count is 3 or 4
                && WindowId.TryParse(arguments[0], out WindowId window)
                && !string.IsNullOrEmpty(arguments[1])
                && !string.IsNullOrEmpty(arguments[2])
                => new TmuxLayoutChangedNotification(
                    window,
                    arguments[1],
                    arguments[2],
                    arguments.Count == 4 ? arguments[3] : string.Empty),
            "session-changed" when arguments.Count >= 2
                && SessionId.TryParse(arguments[0], out SessionId session)
                => new TmuxSessionChangedNotification(session, JoinFrom(arguments, 1)),
            "client-session-changed" when arguments.Count >= 3
                && !string.IsNullOrEmpty(arguments[0])
                && SessionId.TryParse(arguments[1], out SessionId session)
                => new TmuxClientSessionChangedNotification(arguments[0], session, JoinFrom(arguments, 2)),
            "client-detached" when arguments.Count >= 1
                && JoinFrom(arguments, 0) is { Length: > 0 } client
                => new TmuxClientDetachedNotification(client),
            "session-renamed" when arguments.Count >= 2
                && SessionId.TryParse(arguments[0], out SessionId session)
                => new TmuxSessionRenamedNotification(session, JoinFrom(arguments, 1)),
            "sessions-changed" when arguments.Count == 0
                => new TmuxSessionsChangedNotification(),
            "session-window-changed" when arguments is [string sessionText, string windowText]
                && SessionId.TryParse(sessionText, out SessionId session)
                && WindowId.TryParse(windowText, out WindowId window)
                => new TmuxSessionWindowChangedNotification(session, window),
            "paste-buffer-changed" when arguments.Count >= 1
                && JoinFrom(arguments, 0) is { Length: > 0 } buffer
                => new TmuxPasteBufferChangedNotification(buffer),
            "paste-buffer-deleted" when arguments.Count >= 1
                && JoinFrom(arguments, 0) is { Length: > 0 } buffer
                => new TmuxPasteBufferDeletedNotification(buffer),
            "subscription-changed" => ParseSubscriptionChanged(arguments),
            _ => null,
        };
        return notification is not null;
    }

    private static TmuxSubscriptionChangedNotification? ParseSubscriptionChanged(
        IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 6
            || string.IsNullOrEmpty(arguments[0])
            || !SessionId.TryParse(arguments[1], out SessionId session)
            || !TryParseOptionalWindowId(arguments[2], out WindowId? windowId)
            || !TryParseOptionalNonNegativeInt(arguments[3], out int? windowIndex)
            || !TryParseOptionalPaneId(arguments[4], out PaneId? paneId)
            || !string.Equals(arguments[5], ":", StringComparison.Ordinal))
        {
            return null;
        }

        string value = arguments.Count > 6 ? JoinFrom(arguments, 6) : string.Empty;
        return new TmuxSubscriptionChangedNotification(
            arguments[0],
            session,
            windowId,
            windowIndex,
            paneId,
            value);
    }

    private static bool TryParseOptionalWindowId(string text, out WindowId? windowId)
    {
        if (string.Equals(text, "-", StringComparison.Ordinal))
        {
            windowId = null;
            return true;
        }

        if (WindowId.TryParse(text, out WindowId parsed))
        {
            windowId = parsed;
            return true;
        }

        windowId = null;
        return false;
    }

    private static bool TryParseOptionalPaneId(string text, out PaneId? paneId)
    {
        if (string.Equals(text, "-", StringComparison.Ordinal))
        {
            paneId = null;
            return true;
        }

        if (PaneId.TryParse(text, out PaneId parsed))
        {
            paneId = parsed;
            return true;
        }

        paneId = null;
        return false;
    }

    private static bool TryParseOptionalNonNegativeInt(string text, out int? value)
    {
        if (string.Equals(text, "-", StringComparison.Ordinal))
        {
            value = null;
            return true;
        }

        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
        {
            value = parsed;
            return true;
        }

        value = null;
        return false;
    }

    private static string JoinFrom(IReadOnlyList<string> arguments, int startIndex) =>
        arguments.Count - startIndex == 1
            ? arguments[startIndex]
            : string.Join(' ', arguments.Skip(startIndex));
}
