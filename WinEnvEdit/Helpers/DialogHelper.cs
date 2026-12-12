using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinEnvEdit.Helpers;

public static class DialogHelper {
  public static Grid CreateLabelValueGrid(string labelText, FrameworkElement control, int labelWidth = 100, VerticalAlignment labelAlignment = VerticalAlignment.Center) {
    var label = CreateDialogLabel(labelText, labelAlignment);
    Grid.SetColumn(label, 0);
    Grid.SetColumn(control, 1);

    return new Grid {
      ColumnDefinitions = {
        new ColumnDefinition { Width = new GridLength(labelWidth) },
        new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
      },
      Children = {
        label,
        control,
      },
    };
  }

  public static TextBlock CreateDialogLabel(string text, VerticalAlignment alignment = VerticalAlignment.Center) {
    return new TextBlock {
      Text = text,
      Style = Application.Current.Resources["DialogLabelStyle"] as Style,
      VerticalAlignment = alignment,
    };
  }

  public static TextBox CreateDialogTextBox(string initialText = "", bool acceptsReturn = false) {
    return new TextBox {
      Text = initialText,
      TextWrapping = TextWrapping.Wrap,
      AcceptsReturn = acceptsReturn,
      Style = Application.Current.Resources["DialogTextBoxStyle"] as Style,
    };
  }

  public static TextBlock CreateDialogValue(string text, VerticalAlignment alignment = VerticalAlignment.Center, bool isSelectable = true) {
    return new TextBlock {
      Text = text,
      TextWrapping = TextWrapping.Wrap,
      IsTextSelectionEnabled = isSelectable,
      VerticalAlignment = alignment,
    };
  }

  public static StackPanel CreateDialogPanel(IEnumerable<FrameworkElement>? children = null) {
    var panel = new StackPanel {
      Style = Application.Current.Resources["DialogContentPanel"] as Style,
      IsTabStop = true,
    };

    if (children != null) {
      foreach (var child in children) {
        panel.Children.Add(child);
      }
    }

    return panel;
  }

  public static ContentDialog CreateStandardDialog(XamlRoot xamlRoot, string title, object content, string primaryButtonText = "", string closeButtonText = "Cancel") {
    return new ContentDialog {
      Title = title,
      TitleTemplate = Application.Current.Resources["CenteredTitleTemplate"] as DataTemplate,
      Content = content,
      PrimaryButtonText = primaryButtonText,
      CloseButtonText = closeButtonText,
      DefaultButton = string.IsNullOrEmpty(primaryButtonText) ? ContentDialogButton.Close : ContentDialogButton.Primary,
      Style = Application.Current.Resources["StandardContentDialogStyle"] as Style,
      XamlRoot = xamlRoot,
    };
  }
}
