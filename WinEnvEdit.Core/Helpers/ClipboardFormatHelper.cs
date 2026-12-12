namespace WinEnvEdit.Core.Helpers;

public static class ClipboardFormatHelper {
  /// <summary>Parses "name=value"; without a name, the whole text is the value and Name is empty.</summary>
  public static (string Name, string Value) ParseSingleLine(string text) {
    if (string.IsNullOrWhiteSpace(text)) {
      return (string.Empty, string.Empty);
    }

    text = text.Trim();

    var separatorIndex = text.IndexOf('=');
    if (separatorIndex > 0) {
      var name = text[..separatorIndex].Trim();
      var value = text[(separatorIndex + 1)..].Trim();
      return (name, value);
    }

    return (string.Empty, text);
  }

  /// <summary>Parses "name=value" lines, skipping lines without a name.</summary>
  public static List<(string Name, string Value)> ParseMultiLine(string text) {
    var result = new List<(string, string)>();

    if (string.IsNullOrWhiteSpace(text)) {
      return result;
    }

    text = text.Trim();

    foreach (var line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)) {
      var equalsIndex = line.IndexOf('=');
      if (equalsIndex <= 0) {
        continue;
      }

      var name = line[..equalsIndex].Trim();
      var value = line[(equalsIndex + 1)..].Trim();

      if (!string.IsNullOrEmpty(name)) {
        result.Add((name, value));
      }
    }

    return result;
  }
}
