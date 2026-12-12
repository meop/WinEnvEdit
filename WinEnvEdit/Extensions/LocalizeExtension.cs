using Microsoft.UI.Xaml.Markup;

using WinEnvEdit.Helpers;

namespace WinEnvEdit.Extensions;

[MarkupExtensionReturnType(ReturnType = typeof(string))]
public partial class LocalizeExtension : MarkupExtension {
  public string Key { get; set; } = string.Empty;

  // XAML parser requires an explicit parameterless constructor on MarkupExtension subclasses.
  public LocalizeExtension() {
  }

  protected override object ProvideValue() => Localize.Get(Key);
}
