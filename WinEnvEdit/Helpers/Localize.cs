using System.IO;

using Microsoft.Windows.ApplicationModel.Resources;

namespace WinEnvEdit.Helpers;

/// <summary>
/// Uses the MRT Core loader: the Windows.ApplicationModel.Resources one needs package identity.
/// </summary>
public static class Localize {
  // The parameterless ResourceLoader() looks for resources.pri; this PRI is named after the project.
  private static readonly ResourceLoader loader =
    new(Path.Combine(AppContext.BaseDirectory, "WinEnvEdit.pri"));

  /// <summary>Returns the key itself if it is missing, so a typo shows in the UI.</summary>
  public static string Get(string key) {
    var value = loader.GetString(key);
    return string.IsNullOrEmpty(value) ? key : value;
  }
}
