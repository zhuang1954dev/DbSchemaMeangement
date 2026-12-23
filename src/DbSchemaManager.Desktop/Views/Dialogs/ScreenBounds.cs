using Avalonia;
using Avalonia.Controls;

namespace DbSchemaManager.Desktop.Views.Dialogs;

/// <summary>視窗隨內容增高時，高度不超過螢幕工作區，並往上移讓整個視窗留在螢幕內。</summary>
public static class ScreenBounds
{
    public static void Keep(Window window)
    {
        window.Opened += (_, _) => Fit(window);
        window.SizeChanged += (_, _) => Fit(window);
    }

    private static void Fit(Window window)
    {
        if (!window.IsVisible || window.Screens.ScreenFromWindow(window) is not { } screen)
        {
            return;
        }

        var frame = window.FrameSize?.Height - window.ClientSize.Height ?? 0;
        window.MaxHeight = screen.WorkingArea.Height / screen.Scaling - frame;

        var height = (int)Math.Ceiling((window.ClientSize.Height + frame) * screen.Scaling);
        var top = Math.Max(screen.WorkingArea.Y, screen.WorkingArea.Bottom - height);
        if (window.Position.Y > top)
        {
            window.Position = new PixelPoint(window.Position.X, top);
        }
    }
}
