using System.Runtime.InteropServices;

using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

using Windows.Graphics;

using WinEnvEdit.Core.Constants;
using WinEnvEdit.Core.Models;
using WinEnvEdit.Helpers;

using WinRT.Interop;

namespace WinEnvEdit;

public partial class App : Application {
  public App() => InitializeComponent();

  protected override void OnLaunched(LaunchActivatedEventArgs args) {
    var window = new MainWindow();
    var hWnd = WindowNative.GetWindowHandle(window);
    var presenter = window.AppWindow.Presenter as OverlappedPresenter;
    if (presenter is not null) {
      presenter.IsResizable = true;
      presenter.IsMaximizable = true;
      presenter.IsMinimizable = true;
    }

    if (!WindowPlacement.Restore(hWnd, out var maximized)) {
      SetDefaultWindowSize(window);
    }
    else if (maximized) {
      presenter?.Maximize();
    }

    window.AppWindow.Closing += (_, _) => WindowPlacement.Save(hWnd);
    window.Activate();
  }

  private static void SetDefaultWindowSize(Window window) {
    var hWnd = WindowNative.GetWindowHandle(window);
    var windowId = Win32Interop.GetWindowIdFromWindow(hWnd);
    var displayArea = DisplayArea.Primary;

    // Logical (DIPs); AppWindow.Resize and DisplayArea.WorkArea are in physical pixels.
    var resolutions = new (int Width, int Height)[] {
      (Width: 1920, Height: 1080),
      (Width: 1600, Height: 900),
      (Width: WindowConstants.MinWindowWidth, Height: WindowConstants.MinWindowHeight)
    };

    var appWindow = AppWindow.GetFromWindowId(windowId);

    if (displayArea is not null) {
      // onto the primary first, so the scale is the primary's: a move to a monitor of another DPI rescales the window
      appWindow.Move(new PointInt32(displayArea.WorkArea.X, displayArea.WorkArea.Y));
      var dpi = GetDpiForWindow(hWnd);
      var scale = dpi == 0 ? 1.0 : dpi / 96.0;
      var workArea = displayArea.WorkArea;

      var targetWidth = workArea.Width * 0.8;
      var targetHeight = workArea.Height * 0.8;

      foreach (var (Width, Height) in resolutions) {
        var physicalWidth = (int)(Width * scale);
        var physicalHeight = (int)(Height * scale);
        if (physicalWidth <= targetWidth && physicalHeight <= targetHeight) {
          var work = new ScreenRect(workArea.X, workArea.Y, workArea.X + workArea.Width, workArea.Y + workArea.Height);
          var r = ScreenRect.Centered(work, physicalWidth, physicalHeight);
          appWindow.MoveAndResize(new RectInt32(r.Left, r.Top, r.Width, r.Height));
          break;
        }
      }
    }
  }

  [LibraryImport("user32.dll")]
  private static partial uint GetDpiForWindow(IntPtr hWnd);
}
