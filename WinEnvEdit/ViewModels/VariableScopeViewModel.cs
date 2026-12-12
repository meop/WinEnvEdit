using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;

using WinEnvEdit.Core.Helpers;
using WinEnvEdit.Core.Models;
using WinEnvEdit.Core.Services;
using WinEnvEdit.Core.Types;
using WinEnvEdit.Core.Validators;
using WinEnvEdit.Helpers;
using WinEnvEdit.Services;

namespace WinEnvEdit.ViewModels;

public partial class VariableScopeViewModel(IEnvironmentService environmentService, IClipboardService clipboardService, MainWindowViewModel? parentViewModel = null) : ObservableObject {
  private const int DialogLabelWidth = 80;

  [ObservableProperty]
  public partial VariableScope Scope { get; set; }

  [ObservableProperty]
  public partial ObservableCollection<VariableViewModel> Variables { get; set; }

  [ObservableProperty]
  public partial bool ShowVolatileVariables { get; set; } = false;

  [ObservableProperty]
  public partial ObservableCollection<VariableViewModel> FilteredVariables { get; set; }

  [ObservableProperty]
  public partial string SearchText { get; set; } = string.Empty;

  public VariableScopeViewModel(VariableScope scope, IEnvironmentService environmentService, IClipboardService clipboardService, MainWindowViewModel? parentViewModel = null)
      : this(environmentService, clipboardService, parentViewModel) {
    Scope = scope;
    Variables = [];
    FilteredVariables = [];
  }

  partial void OnSearchTextChanged(string value) => UpdateFilteredVariables();

  partial void OnShowVolatileVariablesChanged(bool value) => UpdateFilteredVariables();

  partial void OnVariablesChanged(ObservableCollection<VariableViewModel> value) => UpdateFilteredVariables();

  public void UpdateFilteredVariables() {
    if (FilteredVariables is null || Variables is null) {
      return;
    }

    var shouldShowVolatile = ShowVolatileVariables;
    var search = SearchText?.Trim() ?? string.Empty;
    var hasSearch = search.Length > 0;

    var targetList = new List<VariableViewModel>();
    foreach (var variable in Variables) {
      if (variable.Model.IsRemoved) {
        continue;
      }

      if (!variable.Model.IsVolatile || shouldShowVolatile) {
        if (hasSearch) {
          var nameMatch = variable.Name.Contains(search, StringComparison.OrdinalIgnoreCase);
          var valueMatch = variable.Data.Contains(search, StringComparison.OrdinalIgnoreCase);
          if (!nameMatch && !valueMatch) {
            continue;
          }
        }
        targetList.Add(variable);
      }
    }

    // VMs are reused, so an in-place change leaves the sequence equal and the cards are not regenerated.
    if (FilteredVariables.Count == 0 || !FilteredVariables.SequenceEqual(targetList)) {
      FilteredVariables.Clear();
      foreach (var v in targetList) {
        FilteredVariables.Add(v);
      }
    }
  }

  public void LoadFromRegistry() {
    var allVars = environmentService.GetVariables();
    var newVars = allVars.Where(v => v.Scope == Scope).OrderBy(v => v.Name).ToList();
    RestoreFromVariables(newVars);
  }

  /// <summary>Reconciles in place, so the list does not scroll-bounce or flicker.</summary>
  public void RestoreFromVariables(List<EnvironmentVariableModel> newVars) {
    if (!HasVariablesChanged(newVars)) {
      return;
    }

    // Reusing VMs keeps unchanged rows and their nested path lists from being rebuilt.
    var existingByName = Variables.ToDictionary(v => v.Model.Name, v => v, StringComparer.OrdinalIgnoreCase);
    var keepNames = new HashSet<string>(newVars.Select(v => v.Name), StringComparer.OrdinalIgnoreCase);

    for (var i = Variables.Count - 1; i >= 0; i--) {
      if (!keepNames.Contains(Variables[i].Model.Name)) {
        Variables.RemoveAt(i);
      }
    }

    for (var i = 0; i < newVars.Count; i++) {
      var newVar = newVars[i];

      if (existingByName.TryGetValue(newVar.Name, out var existing)
          && existing.Model.IsVolatile == newVar.IsVolatile) {
        var currentIndex = Variables.IndexOf(existing);
        if (currentIndex != i) {
          Variables.Move(currentIndex, i);
        }
        existing.UpdateFrom(newVar);
      }
      else {
        if (existing is not null) {
          Variables.Remove(existing);
        }

        var viewModel = new VariableViewModel(newVar, clipboardService, RemoveVariable, () => parentViewModel?.UpdatePendingChangesState());
        Variables.Insert(i, viewModel);
      }
    }

    UpdateFilteredVariables();
  }

  /// <summary>newVars need not be sorted.</summary>
  private bool HasVariablesChanged(List<EnvironmentVariableModel> newVars) {
    if (Variables.Count != newVars.Count) {
      return true;
    }

    var currentByName = Variables.ToDictionary(
      v => v.Model.Name,
      v => v.Model,
      StringComparer.OrdinalIgnoreCase
    );

    foreach (var newVar in newVars) {
      if (!currentByName.TryGetValue(newVar.Name, out var current)) {
        return true;
      }

      if (current.Data != newVar.Data ||
          current.Type != newVar.Type ||
          current.IsAdded != newVar.IsAdded ||
          current.IsRemoved != newVar.IsRemoved ||
          current.IsVolatile != newVar.IsVolatile) {
        return true;
      }
    }

    return false;
  }

  public void AddVariable(string name, string value, RegistryValueKind type) {
    var existingActiveViewModel = Variables.FirstOrDefault(v =>
      !v.Model.IsRemoved &&
      string.Equals(v.Model.Name, name, StringComparison.OrdinalIgnoreCase));

    if (existingActiveViewModel != null) {
      if (existingActiveViewModel.Model.IsVolatile) {
        return;
      }

      if (existingActiveViewModel.Data == value) {
        return;
      }

      // An existing variable keeps its Type, which the snapshot holds; paste carries none.
      existingActiveViewModel.Data = value;
      return;
    }

    var existingDeletedViewModel = Variables.FirstOrDefault(v =>
      v.Model.IsRemoved &&
      string.Equals(v.Model.Name, name, StringComparison.OrdinalIgnoreCase));

    if (existingDeletedViewModel != null) {
      // Restored in place, so a delete and re-add is clean.
      existingDeletedViewModel.Model.IsRemoved = false;

      if (existingDeletedViewModel.Data != value) {
        existingDeletedViewModel.Data = value;
      }

      UpdateFilteredVariables();
      parentViewModel?.UpdatePendingChangesState();
      return;
    }

    var variable = new EnvironmentVariableModel {
      Name = name,
      Data = value,
      Scope = Scope,
      Type = type,
      IsAdded = true,
      IsRemoved = false,
    };

    var newViewModel = new VariableViewModel(variable, clipboardService, RemoveVariable, () => parentViewModel?.UpdatePendingChangesState());

    var insertIndex = 0;
    for (var i = 0; i < Variables.Count; i++) {
      if (string.Compare(name, Variables[i].Name, StringComparison.OrdinalIgnoreCase) < 0) {
        insertIndex = i;
        break;
      }
      insertIndex = i + 1;
    }

    Variables.Insert(insertIndex, newViewModel);
    UpdateFilteredVariables();
    parentViewModel?.UpdatePendingChangesState();
  }

  public void RemoveVariable(VariableViewModel variable) {
    if (variable.Model.IsAdded) {
      Variables.Remove(variable);
    }
    else {
      // Kept until save, which deletes it.
      variable.Model.IsRemoved = true;
    }

    UpdateFilteredVariables();
    parentViewModel?.UpdatePendingChangesState();
  }

  /// <summary>Resyncs the ListView visual after a drop.</summary>
  public void ResyncFilteredVariables() {
    var ordered = FilteredVariables.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList();
    FilteredVariables.Clear();
    foreach (var variable in ordered) {
      FilteredVariables.Add(variable);
    }
  }

  public IEnumerable<EnvironmentVariableModel> GetAllVariables() => Variables.Select(v => v.Model);

  public void CleanupAfterSave() {
    foreach (var variable in Variables.ToList()) {
      if (variable.Model.IsRemoved) {
        Variables.Remove(variable);
      }
      else {
        variable.Model.IsAdded = false;
      }
    }
    UpdateFilteredVariables();
  }

  [RelayCommand]
  private async Task Add() {
    if (parentViewModel?.XamlRoot is null) {
      return;
    }

    var nameTextBox = DialogHelper.CreateDialogTextBox();
    var valueTextBox = DialogHelper.CreateDialogTextBox();

    var stringRadio = new RadioButton {
      Content = "String (REG_SZ)",
      IsChecked = true,
      Margin = new Thickness(0, 0, 12, 0),
    };

    var expandStringRadio = new RadioButton {
      Content = "Expandable String (REG_EXPAND_SZ)",
      IsChecked = false,
    };

    var typePanel = new StackPanel {
      Orientation = Orientation.Horizontal,
      Children = {
        stringRadio,
        expandStringRadio,
      },
    };

    var nameGrid = DialogHelper.CreateLabelValueGrid(Localize.Get("NameLabel"), nameTextBox, labelWidth: DialogLabelWidth);
    var dataGrid = DialogHelper.CreateLabelValueGrid(Localize.Get("DataLabel"), valueTextBox, labelWidth: DialogLabelWidth);
    var typeGrid = DialogHelper.CreateLabelValueGrid(Localize.Get("TypeLabel"), typePanel, labelWidth: DialogLabelWidth);

    var errorPanel = new StackPanel {
      Margin = new Thickness(0, 4, 0, 0),
      Spacing = 4,
    };

    var contentPanel = DialogHelper.CreateDialogPanel([
      nameGrid,
      dataGrid,
      typeGrid,
      errorPanel,
    ]);

    var dialog = DialogHelper.CreateStandardDialog(parentViewModel.XamlRoot, Localize.Get("AddDialogTitle"), contentPanel, Localize.Get("OkayButton"), Localize.Get("CancelButton"));
    dialog.IsPrimaryButtonEnabled = false;

    var errorBrush = Application.Current.Resources["SystemFillColorCriticalBrush"] as SolidColorBrush;
    var normalBrush = nameTextBox.BorderBrush;
    var standardThickness = (Thickness)Application.Current.Resources["StandardBorderThickness"];

    void ValidateInput() {
      var name = nameTextBox.Text;
      var data = valueTextBox.Text;

      var nameErrors = VariableValidator.ValidateNameAllErrors(name);
      var dataErrors = VariableValidator.ValidateDataAllErrors(data);

      var nameValid = nameErrors.Count == 0;
      var dataValid = dataErrors.Count == 0;

      nameTextBox.BorderBrush = nameValid ? normalBrush : errorBrush;
      nameTextBox.BorderThickness = standardThickness;

      valueTextBox.BorderBrush = dataValid ? normalBrush : errorBrush;
      valueTextBox.BorderThickness = standardThickness;

      errorPanel.Children.Clear();

      var errorStyle = Application.Current.Resources["ErrorMessageStyle"] as Style;

      foreach (var error in nameErrors) {
        errorPanel.Children.Add(new TextBlock {
          Style = errorStyle,
          Text = $"{Localize.Get("NameLabel")} {error}",
        });
      }

      foreach (var error in dataErrors) {
        errorPanel.Children.Add(new TextBlock {
          Style = errorStyle,
          Text = $"{Localize.Get("DataLabel")} {error}",
        });
      }

      dialog.IsPrimaryButtonEnabled = nameValid && dataValid;
    }

    nameTextBox.TextChanged += (s, e) => ValidateInput();
    valueTextBox.TextChanged += (s, e) => ValidateInput();

    nameTextBox.Loaded += (s, e) => nameTextBox.Focus(FocusState.Programmatic);
    dialog.Opened += (s, e) => ValidateInput();

    var result = await dialog.ShowAsync();

    if (result == ContentDialogResult.Primary) {
      var name = nameTextBox.Text.Trim();
      var data = valueTextBox.Text;

      var type = expandStringRadio.IsChecked == true
        ? RegistryValueKind.ExpandString
        : RegistryValueKind.String;

      AddVariable(name, data, type);
    }
  }

  [RelayCommand]
  private void CopyAll() {
    var lines = FilteredVariables.Where(v => !v.Model.IsVolatile).Select(v => $"{v.Name}={v.Data}");
    var text = string.Join(Environment.NewLine, lines);
    clipboardService.SetText(text);
  }

  [RelayCommand]
  private async Task PasteAll() {
    var text = await clipboardService.GetText();
    if (string.IsNullOrWhiteSpace(text)) {
      return;
    }

    var parsed = ClipboardFormatHelper.ParseMultiLine(text);

    void ApplyAll() {
      foreach (var (name, value) in parsed) {
        AddVariable(name, value, RegistryValueKind.String);
      }
    }

    if (parentViewModel is not null) {
      parentViewModel.RunBatch(ApplyAll);
    }
    else {
      ApplyAll();
    }
  }
}
