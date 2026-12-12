using WinEnvEdit.Core.Models;

namespace WinEnvEdit.Core.Services;

public interface IStateSnapshotService {
  /// <summary>Call after loading from the registry or saving.</summary>
  public void CaptureSnapshot(IEnumerable<EnvironmentVariableModel> variables);

  public bool IsDirty(IEnumerable<EnvironmentVariableModel> currentVariables);

  /// <summary>Added, removed and modified variables, relative to the snapshot.</summary>
  public IEnumerable<EnvironmentVariableModel> GetChangedVariables(IEnumerable<EnvironmentVariableModel> currentVariables);
}
