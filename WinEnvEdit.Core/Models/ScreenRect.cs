namespace WinEnvEdit.Core.Models;

/// <summary>A rectangle in screen pixels, right and bottom exclusive.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom) {
  public int Width => Right - Left;

  public int Height => Bottom - Top;

  /// <summary>Moves this wholly onto work, shrunk to fit it but no smaller than the least size. A least size larger than
  /// work keeps the top left on work.</summary>
  public ScreenRect Onto(ScreenRect work, int leastWidth, int leastHeight) {
    var width = Math.Max(Math.Min(Width, work.Width), leastWidth);
    var height = Math.Max(Math.Min(Height, work.Height), leastHeight);
    var left = Math.Max(Math.Min(Left, work.Right - width), work.Left);
    var top = Math.Max(Math.Min(Top, work.Bottom - height), work.Top);
    return new ScreenRect(left, top, left + width, top + height);
  }

  /// <summary>A size centered on work.</summary>
  public static ScreenRect Centered(ScreenRect work, int width, int height) {
    var left = work.Left + ((work.Width - width) / 2);
    var top = work.Top + ((work.Height - height) / 2);
    return new ScreenRect(left, top, left + width, top + height);
  }
}
