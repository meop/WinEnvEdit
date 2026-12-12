using Microsoft.Win32;

namespace WinEnvEdit.Core.Types;

public abstract record VariableDelta(VariableScope Scope, string Name);

public record VariableAdded(
  VariableScope Scope,
  string Name,
  string Data,
  RegistryValueKind Type,
  bool IsVolatile,
  bool IsAdded,
  bool IsRemoved
) : VariableDelta(Scope, Name);

public record VariableRemoved(
  VariableScope Scope,
  string Name,
  string Data,
  RegistryValueKind Type,
  bool IsVolatile,
  bool IsAdded,
  bool IsRemoved
) : VariableDelta(Scope, Name);

public record VariableModified(
  VariableScope Scope,
  string Name,
  string OldData,
  string NewData,
  RegistryValueKind OldType,
  RegistryValueKind NewType
) : VariableDelta(Scope, Name);

public record StateDelta(List<VariableDelta> Changes) {
  public bool IsEmpty => Changes.Count == 0;
}
