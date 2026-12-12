using WinEnvEdit.Core.Models;

namespace WinEnvEdit.Core.Services;

public interface IEnvironmentService {
  public List<EnvironmentVariableModel> GetVariables();

  /// <summary>Prompts for elevation if any system variables are present.</summary>
  public Task SaveVariables(IEnumerable<EnvironmentVariableModel> variables);
}
