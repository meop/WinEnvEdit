using System.Runtime.InteropServices;

using WinEnvEdit.Core.Constants;
using WinEnvEdit.Core.Models;

namespace WinEnvEdit.Helpers;

/// <summary>Keeps the main window's place between runs with Windows' own window placement, written when it closes.</summary>
public static partial class WindowPlacement {
  private const int SwHide = 0;
  private const int SwShowMinimized = 2;
  private const int SwShowMaximized = 3;
  private const int WpfRestoreToMaximized = 2;
  private const uint MonitorDefaultToNearest = 2;
  private const int SmCxSizeFrame = 32;
  private const int SmCxPaddedBorder = 92;
  private const uint SwpNoZOrder = 0x0004;
  private const uint SwpNoActivate = 0x0010;

  private static string FilePath => Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinEnvEdit", "window.txt");

  /// <summary>Puts the window where it was last, without showing it. False when no place is kept.</summary>
  public static bool Restore(IntPtr hwnd, out bool maximized) {
    maximized = false;
    WindowPlace? place;
    try {
      place = WindowPlace.Parse(File.ReadAllText(FilePath));
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
      return false;
    }

    if (place is null) {
      return false;
    }

    var placement = new WINDOWPLACEMENT {
      Length = Marshal.SizeOf<WINDOWPLACEMENT>(),
      ShowCmd = SwHide,
      MinPosition = new POINT { X = -1, Y = -1 },
      MaxPosition = new POINT { X = -1, Y = -1 },
      NormalPosition = new RECT { Left = place.Left, Top = place.Top, Right = place.Right, Bottom = place.Bottom },
    };

    // Windows moves a place on no monitor now back onto one. The first call can move the window to a monitor of
    // another DPI, which rescales it; the second sets the size there.
    if (!SetWindowPlacement(hwnd, ref placement) || !SetWindowPlacement(hwnd, ref placement)) {
      return false;
    }

    FitOntoMonitor(hwnd);
    maximized = place.Maximized;
    return true;
  }

  // Windows only moves a place that is on no monitor; one mostly off its monitor is moved wholly onto it here.
  private static void FitOntoMonitor(IntPtr hwnd) {
    var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
    if (!GetWindowRect(hwnd, out var bounds)
      || !GetMonitorInfoW(MonitorFromWindow(hwnd, MonitorDefaultToNearest), ref info)) {
      return;
    }

    var dpi = GetDpiForWindow(hwnd);
    if (dpi == 0) {
      return;
    }

    // The frame's invisible resize border may lie past the work area on the sides and bottom, as a snapped window's does.
    var border = GetSystemMetricsForDpi(SmCxSizeFrame, dpi) + GetSystemMetricsForDpi(SmCxPaddedBorder, dpi);
    var w = info.Work;
    var work = new ScreenRect(w.Left - border, w.Top, w.Right + border, w.Bottom + border);
    var r = new ScreenRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    var fit = r.Onto(work, (int)(WindowConstants.MinWindowWidth * dpi / 96.0), (int)(WindowConstants.MinWindowHeight * dpi / 96.0));
    if (fit != r) {
      SetWindowPos(hwnd, IntPtr.Zero, fit.Left, fit.Top, fit.Width, fit.Height, SwpNoZOrder | SwpNoActivate);
    }
  }

  public static void Save(IntPtr hwnd) {
    var placement = new WINDOWPLACEMENT { Length = Marshal.SizeOf<WINDOWPLACEMENT>() };
    if (!GetWindowPlacement(hwnd, ref placement)) {
      return;
    }

    // A minimized window comes back as it was before.
    var maximized = placement.ShowCmd == SwShowMaximized
      || (placement.ShowCmd == SwShowMinimized && (placement.Flags & WpfRestoreToMaximized) != 0);
    var r = placement.NormalPosition;
    var place = new WindowPlace(r.Left, r.Top, r.Right, r.Bottom, maximized);
    try {
      Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
      File.WriteAllText(FilePath, place.Format());
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
    }
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct POINT {
    public int X;
    public int Y;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct RECT {
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct MONITORINFO {
    public int Size;
    public RECT Monitor;
    public RECT Work;
    public uint Flags;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct WINDOWPLACEMENT {
    public int Length;
    public int Flags;
    public int ShowCmd;
    public POINT MinPosition;
    public POINT MaxPosition;
    public RECT NormalPosition;
  }

  [LibraryImport("user32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static partial bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT placement);

  [LibraryImport("user32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static partial bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT placement);

  [LibraryImport("user32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static partial bool GetWindowRect(IntPtr hWnd, out RECT rect);

  [LibraryImport("user32.dll")]
  private static partial IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

  [LibraryImport("user32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static partial bool GetMonitorInfoW(IntPtr monitor, ref MONITORINFO info);

  [LibraryImport("user32.dll")]
  private static partial uint GetDpiForWindow(IntPtr hWnd);

  [LibraryImport("user32.dll")]
  private static partial int GetSystemMetricsForDpi(int index, uint dpi);

  [LibraryImport("user32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static partial bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
