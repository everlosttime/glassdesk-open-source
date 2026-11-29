using GlassDesk.Platform.Interop;

namespace GlassDesk.Platform.Shell;

internal static class CaptureOverlayWindow
{
    private const int WsExTopmost = 0x00000008;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoRedirectionBitmap = 0x00200000;
    private const int SelectionStyles = WsExTopmost | WsExToolWindow | WsExNoRedirectionBitmap;
    private const string SnippingToolIdentity = "Microsoft.ScreenSketch_8wekyb3d8bbwe!";

    internal static bool IsMatch(nint window, ReadOnlySpan<char> className)
    {
        if (className is not ("XamlWindow" or "CEF-OSC-WIDGET")
            || User32.GetWindowThreadProcessId(window, out var processId) == 0)
            return false;

        var styles = User32.GetWindowLong(window, User32.GwlExStyle);
        if (className is "XamlWindow")
        {
            // Match the selection surface independently of its localized window title.
            return (styles & SelectionStyles) == SelectionStyles
                && WindowIdentity.TryGetProcessAumid(processId)?.StartsWith(SnippingToolIdentity,
                    StringComparison.OrdinalIgnoreCase) == true;
        }

        // The NVIDIA App uses this host for its capture menu and desktop overlay effects.
        return (styles & WsExToolWindow) != 0
            && string.Equals(Path.GetFileName(WindowLocator.TryReadImagePath(processId)), "NVIDIA Overlay.exe",
                StringComparison.OrdinalIgnoreCase);
    }
}
