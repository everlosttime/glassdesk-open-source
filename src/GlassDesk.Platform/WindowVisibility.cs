using GlassDesk.Platform.Interop;

namespace GlassDesk.Platform;

internal static class WindowVisibility
{
    private const int WsExTransparent = 0x00000020;
    private const int WsExLayered = 0x00080000;
    private const uint LwaAlpha = 0x02;

    internal static bool IsTransparentOverlay(nint window, ReadOnlySpan<char> className, int extendedStyle)
    {
        // The handwriting canvas stays visible even when it draws nothing.
        if (className.StartsWith("ShellHandwritingCanvas {", StringComparison.Ordinal))
            return true;

        if ((extendedStyle & WsExLayered) == 0)
            return false;

        // Explorer's drag affordance uses a click-through XAML host wider than its visible content.
        if (className is "XamlExplorerHostIslandWindow" && (extendedStyle & WsExTransparent) != 0)
            return true;

        return User32.GetLayeredWindowAttributes(window, out _, out var alpha, out var flags)
            && (flags & LwaAlpha) != 0 && alpha == 0;
    }
}
