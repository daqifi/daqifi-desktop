using System.Windows;

namespace Daqifi.Desktop.Helpers;

/// <summary>
/// Keeps a window inside the part of the screen that the taskbar leaves free.
/// </summary>
public static class WindowPlacement
{
    /// <summary>
    /// Moves <paramref name="window"/> the shortest distance that puts it inside <paramref name="workArea"/>,
    /// and shrinks it only when it is larger than that area.
    /// </summary>
    /// <param name="window">The window's bounds.</param>
    /// <param name="workArea">The screen area without the taskbar, in the same units.</param>
    /// <returns>The bounds to give the window.</returns>
    public static Rect FitInside(Rect window, Rect workArea)
    {
        var width = Math.Min(window.Width, workArea.Width);
        var height = Math.Min(window.Height, workArea.Height);

        // Not Right - width and Bottom - height: on a scaled screen those can round to just below Left and
        // Top, and Clamp throws when its maximum is below its minimum.
        return new Rect(
            Math.Clamp(window.Left, workArea.Left, workArea.Left + (workArea.Width - width)),
            Math.Clamp(window.Top, workArea.Top, workArea.Top + (workArea.Height - height)),
            width,
            height);
    }
}
