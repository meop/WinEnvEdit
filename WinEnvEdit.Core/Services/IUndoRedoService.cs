using WinEnvEdit.Core.Models;

namespace WinEnvEdit.Core.Services;

public interface IUndoRedoService {
  public void Reset(IEnumerable<EnvironmentVariableModel> variables);

  public void PushState(IEnumerable<EnvironmentVariableModel> variables);

  /// <returns>The restored state, or null if there is nothing to undo.</returns>
  public IEnumerable<EnvironmentVariableModel>? Undo();

  /// <returns>The restored state, or null if there is nothing to redo.</returns>
  public IEnumerable<EnvironmentVariableModel>? Redo();

  /// <summary>Makes the next <see cref="PushState"/> a new undo step. Call after a checkpoint such as a save.</summary>
  public void BreakCoalescing();

  public bool CanUndo { get; }

  public bool CanRedo { get; }
}
