using Microsoft.CodeAnalysis;

namespace LibTmux.Analyzers;

internal static class DiagnosticDescriptors
{
    private const string Category = "Usage";

    internal static readonly DiagnosticDescriptor DiscardedReplacementHandle = new(
        id: "LIBTMUX001",
        title: "Do not discard an immutable replacement handle",
        messageFormat: "'{0}' returns a new immutable '{1}' handle; assign it or discard it explicitly with '_ ='",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "LibTmux Session, Window, and Pane handles are immutable snapshots. State-changing methods covered by this rule (RefreshAsync, RenameAsync, ResizeAsync, SetWidthAsync, SetHeightAsync, SetTitleAsync, MoveAsync, SelectLayoutAsync, SelectNextLayoutAsync, SelectPreviousLayoutAsync, RotateAsync, and BreakAsync) return a new handle instead of mutating the receiver. Side-effect-oriented methods such as SendEnterAsync, SelectAsync, AttachAsync, SwitchClientAsync, ClearAsync, and ResetAsync are intentionally excluded.");

    internal static readonly DiagnosticDescriptor DoubleEnter = new(
        id: "LIBTMUX002",
        title: "Avoid sending Enter twice after SendTextAsync",
        messageFormat: "'{0}' already sends Enter before this 'SendEnterAsync' call; pass 'enter: false' or remove 'SendEnterAsync'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Pane.SendTextAsync sends Enter by default. Calling SendEnterAsync immediately afterwards presses Enter twice; pass enter: false or use SendTextAndWaitAsync.");
}
