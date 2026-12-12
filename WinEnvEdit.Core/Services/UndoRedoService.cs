using WinEnvEdit.Core.Models;
using WinEnvEdit.Core.Types;

namespace WinEnvEdit.Core.Services;

/// <summary>Stores deltas, not whole states, to save memory.</summary>
public class UndoRedoService : IUndoRedoService {
  private const int MaxHistoryDepth = 50;

  private readonly Stack<StateDelta> undoStack = new();
  private readonly Stack<StateDelta> redoStack = new();
  private List<EnvironmentVariableModel> currentState = [];

  // The top undo entry is an open edit run that a following same-variable change may merge into.
  private bool canCoalesce;

  public bool CanUndo => undoStack.Count > 0;
  public bool CanRedo => redoStack.Count > 0;

  public void Reset(IEnumerable<EnvironmentVariableModel> variables) {
    undoStack.Clear();
    redoStack.Clear();
    currentState = DeepCopy(variables);
    canCoalesce = false;
  }

  public void PushState(IEnumerable<EnvironmentVariableModel> variables) {
    var newState = DeepCopy(variables);
    var delta = ComputeDelta(currentState, newState);

    if (delta.IsEmpty) {
      return;
    }

    currentState = newState;
    redoStack.Clear();

    // Per-keystroke edits to one variable undo as one step.
    if (canCoalesce
        && undoStack.Count > 0
        && undoStack.Peek().Changes is [VariableModified previous]
        && delta.Changes is [VariableModified current]
        && previous.Scope == current.Scope
        && string.Equals(previous.Name, current.Name, StringComparison.OrdinalIgnoreCase)) {
      undoStack.Pop();
      if (previous.OldData != current.NewData || previous.OldType != current.NewType) {
        undoStack.Push(new StateDelta([
          new VariableModified(previous.Scope, previous.Name, previous.OldData, current.NewData, previous.OldType, current.NewType),
        ]));
      }
      else {
        canCoalesce = false;
      }
      return;
    }

    undoStack.Push(delta);
    canCoalesce = true;

    if (undoStack.Count > MaxHistoryDepth) {
      var tempList = undoStack.ToList();
      tempList.RemoveAt(tempList.Count - 1);
      undoStack.Clear();
      foreach (var item in tempList.AsEnumerable().Reverse()) {
        undoStack.Push(item);
      }
    }
  }

  public void BreakCoalescing() => canCoalesce = false;

  public IEnumerable<EnvironmentVariableModel>? Undo() {
    if (!CanUndo) {
      return null;
    }

    var delta = undoStack.Pop();
    var reversedDelta = ReverseDelta(delta);

    redoStack.Push(delta);
    currentState = ApplyDelta(currentState, reversedDelta);
    canCoalesce = false;

    return DeepCopy(currentState);
  }

  public IEnumerable<EnvironmentVariableModel>? Redo() {
    if (!CanRedo) {
      return null;
    }

    var delta = redoStack.Pop();
    undoStack.Push(delta);
    currentState = ApplyDelta(currentState, delta);
    canCoalesce = false;

    return DeepCopy(currentState);
  }

  /// <summary>Removed variables are pending deletes and count as absent.</summary>
  internal static StateDelta ComputeDelta(List<EnvironmentVariableModel> fromState, List<EnvironmentVariableModel> toState) {
    var changes = new List<VariableDelta>();

    var comparer = new TupleComparer();
    var fromDict = fromState
      .Where(v => !v.IsRemoved)
      .ToDictionary(
        v => (v.Scope, v.Name),
        v => v,
        comparer
      );

    var toDict = toState
      .Where(v => !v.IsRemoved)
      .ToDictionary(
        v => (v.Scope, v.Name),
        v => v,
        comparer
      );

    foreach (var toVar in toState.Where(v => !v.IsRemoved)) {
      var key = (toVar.Scope, toVar.Name);
      if (!fromDict.TryGetValue(key, out var fromVar)) {
        changes.Add(new VariableAdded(
          toVar.Scope,
          toVar.Name,
          toVar.Data,
          toVar.Type,
          toVar.IsVolatile,
          toVar.IsAdded,
          toVar.IsRemoved
        ));
      }
      else if (fromVar.Data != toVar.Data || fromVar.Type != toVar.Type) {
        changes.Add(new VariableModified(
          toVar.Scope,
          toVar.Name,
          fromVar.Data,
          toVar.Data,
          fromVar.Type,
          toVar.Type
        ));
      }
    }

    foreach (var fromVar in fromState.Where(v => !v.IsRemoved)) {
      var key = (fromVar.Scope, fromVar.Name);
      if (!toDict.ContainsKey(key)) {
        changes.Add(new VariableRemoved(
          fromVar.Scope,
          fromVar.Name,
          fromVar.Data,
          fromVar.Type,
          fromVar.IsVolatile,
          fromVar.IsAdded,
          fromVar.IsRemoved
        ));
      }
    }

    return new StateDelta(changes);
  }

  /// <summary>Returns a new list; state is not changed.</summary>
  internal static List<EnvironmentVariableModel> ApplyDelta(List<EnvironmentVariableModel> state, StateDelta delta) {
    var result = DeepCopy(state);

    foreach (var change in delta.Changes) {
      switch (change) {
        case VariableAdded added:
          result.RemoveAll(v =>
            v.Scope == added.Scope &&
            string.Equals(v.Name, added.Name, StringComparison.OrdinalIgnoreCase)
          );
          result.Add(new EnvironmentVariableModel {
            Scope = added.Scope,
            Name = added.Name,
            Data = added.Data,
            Type = added.Type,
            IsVolatile = added.IsVolatile,
            IsAdded = added.IsAdded,
            IsRemoved = added.IsRemoved,
          });
          break;

        case VariableRemoved removed:
          result.RemoveAll(v =>
            v.Scope == removed.Scope &&
            string.Equals(v.Name, removed.Name, StringComparison.OrdinalIgnoreCase)
          );
          break;

        case VariableModified modified:
          var existing = result.FirstOrDefault(v =>
            v.Scope == modified.Scope &&
            string.Equals(v.Name, modified.Name, StringComparison.OrdinalIgnoreCase)
          );
          if (existing != null) {
            existing.Data = modified.NewData;
            existing.Type = modified.NewType;
          }
          break;
      }
    }

    return [.. result.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)];
  }

  internal static StateDelta ReverseDelta(StateDelta delta) {
    var reversed = new List<VariableDelta>();

    foreach (var change in delta.Changes) {
      reversed.Add(change switch {
        VariableAdded added => new VariableRemoved(
          added.Scope,
          added.Name,
          added.Data,
          added.Type,
          added.IsVolatile,
          added.IsAdded,
          added.IsRemoved
        ),
        VariableRemoved removed => new VariableAdded(
          removed.Scope,
          removed.Name,
          removed.Data,
          removed.Type,
          removed.IsVolatile,
          removed.IsAdded,
          removed.IsRemoved
        ),
        VariableModified modified => new VariableModified(
          modified.Scope,
          modified.Name,
          modified.NewData,
          modified.OldData,
          modified.NewType,
          modified.OldType
        ),
        _ => throw new InvalidOperationException($"Unknown delta type: {change.GetType().Name}")
      });
    }

    return new StateDelta(reversed);
  }

  internal static List<EnvironmentVariableModel> DeepCopy(IEnumerable<EnvironmentVariableModel> variables) {
    return [.. variables.Select(v => new EnvironmentVariableModel {
      Name = v.Name,
      Data = v.Data,
      Scope = v.Scope,
      Type = v.Type,
      IsVolatile = v.IsVolatile,
      IsAdded = v.IsAdded,
      IsRemoved = v.IsRemoved,
    })];
  }

  private class TupleComparer : IEqualityComparer<(VariableScope Scope, string Name)> {
    public bool Equals((VariableScope Scope, string Name) x, (VariableScope Scope, string Name) y) =>
      x.Scope == y.Scope && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

    public int GetHashCode((VariableScope Scope, string Name) obj) =>
      HashCode.Combine(obj.Scope, obj.Name.ToUpperInvariant());
  }
}
