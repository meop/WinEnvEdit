namespace WinEnvEdit.Core.Helpers;

public static class PathListHelper {
  public static List<string> SplitPathList(string pathList) {
    if (string.IsNullOrWhiteSpace(pathList)) {
      return [];
    }

    return [.. pathList
      .Split(';', StringSplitOptions.RemoveEmptyEntries)
      .Select(p => p.Trim())];
  }

  public static string JoinPathList(IEnumerable<string> paths) => string.Join(";", paths);

  /// <summary>The index-wise edits that turn currentPaths into newPaths.</summary>
  public static (List<(int Index, string NewValue)> ItemsToUpdate, List<string> ItemsToAdd, int CountToRemove) ReconcilePathLists(List<string> currentPaths, List<string> newPaths) {
    var itemsToUpdate = new List<(int, string)>();
    var itemsToAdd = new List<string>();
    var countToRemove = 0;

    for (var i = 0; i < newPaths.Count; i++) {
      if (i < currentPaths.Count) {
        if (currentPaths[i] != newPaths[i]) {
          itemsToUpdate.Add((i, newPaths[i]));
        }
      }
      else {
        itemsToAdd.Add(newPaths[i]);
      }
    }

    if (currentPaths.Count > newPaths.Count) {
      countToRemove = currentPaths.Count - newPaths.Count;
    }

    return (itemsToUpdate, itemsToAdd, countToRemove);
  }
}
