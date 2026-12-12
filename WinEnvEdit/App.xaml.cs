using System.Runtime.InteropServices;

using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

using Windows.Graphics;

using WinEnvEdit.Core.Constants;

using WinRT.Interop;

namespace WinEnvEdit;

public partial class App : Application {
  public App() => InitializeComponent();

  protected override void OnLaunched(LaunchActivatedEventArgs args) {
    var window = new MainWindow();
    SetDefaultWindowSize(window);
    window.Activate();
  }

  private static void SetDefaultWindowSize(Window window) {
    var hWnd = WindowNative.GetWindowHandle(window);
    var windowId = Win32Interop.GetWindowIdFromWindow(hWnd);
    var displayArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);

    // Logical (DIPs); AppWindow.Resize and DisplayArea.WorkArea are in physical pixels.
    var resolutions = new (int Width, int Height)[] {
      (Width: 1920, Height: 1080),
      (Width: 1600, Height: 900),
      (Width: WindowConstants.MinWindowWidth, Height: WindowConstants.MinWindowHeight)
    };

    var appWindow = AppWindow.GetFromWindowId(windowId);

    if (appWindow.Presenter is OverlappedPresenter presenter) {
      presenter.IsResizable = true;
      presenter.IsMaximizable = true;
      presenter.IsMinimizable = true;
    }

    if (displayArea is not null) {
      var dpi = GetDpiForWindow(hWnd);
      var scale = dpi == 0 ? 1.0 : dpi / 96.0;
      var workArea = displayArea.WorkArea;

      var targetWidth = workArea.Width * 0.8;
      var targetHeight = workArea.Height * 0.8;

      foreach (var (Width, Height) in resolutions) {
        var physicalWidth = (int)(Width * scale);
        var physicalHeight = (int)(Height * scale);
        if (physicalWidth <= targetWidth && physicalHeight <= targetHeight) {
          appWindow.Resize(new SizeInt32(physicalWidth, physicalHeight));
          break;
        }
      }
    }
  }

  [LibraryImport("user32.dll")]
  private static partial uint GetDpiForWindow(IntPtr hWnd);
}
