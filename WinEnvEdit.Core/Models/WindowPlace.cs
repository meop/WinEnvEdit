using System.Globalization;

namespace WinEnvEdit.Core.Models;

/// <summary>A window's restored bounds in workspace pixels, as Windows' window placement has them, and whether it was maximized.</summary>
public sealed record WindowPlace(int Left, int Top, int Right, int Bottom, bool Maximized) {
  public string Format() => string.Create(CultureInfo.InvariantCulture, $"{Left} {Top} {Right} {Bottom} {(Maximized ? 1 : 0)}");

  public static WindowPlace? Parse(string text) {
    var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (parts.Length != 5) {
      return null;
    }

    var numbers = new int[5];
    for (var i = 0; i < parts.Length; i++) {
      if (!int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out numbers[i])) {
        return null;
      }
    }

    var (left, top, right, bottom, maximized) = (numbers[0], numbers[1], numbers[2], numbers[3], numbers[4]);
    // Far larger than any desktop, so a damaged file cannot ask for a size Windows overflows on.
    const long largest = 100_000;
    if (right <= left || bottom <= top || (long)right - left > largest || (long)bottom - top > largest || maximized is not (0 or 1)) {
      return null;
    }

    return new WindowPlace(left, top, right, bottom, maximized == 1);
  }
}
