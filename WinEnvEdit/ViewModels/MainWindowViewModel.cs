using System.Reflection;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using WinEnvEdit.Core.Constants;
using WinEnvEdit.Core.Helpers;
using WinEnvEdit.Core.Models;
using WinEnvEdit.Core.Services;
using WinEnvEdit.Core.Types;
using WinEnvEdit.Helpers;
using WinEnvEdit.Services;

namespace WinEnvEdit.ViewModels;

public partial class MainWindowViewModel : ObservableObject {
  private readonly IEnvironmentService environmentService;
  private readonly Window window;
  private readonly IFileService fileService;
  private readonly IStateSnapshotService stateService;
  private readonly IUndoRedoService undoRedoService;
  private readonly IDialogService dialogService;
  private bool isRestoringState = false;
  private bool isBatching = false;

  public XamlRoot? XamlRoot => window?.Content?.XamlRoot;

  [ObservableProperty]
  public partial VariableScopeViewModel SystemVariables { get; set; }

  [ObservableProperty]
  public partial VariableScopeViewModel UserVariables { get; set; }

  [ObservableProperty]
  [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
  public partial bool HasPendingChanges { get; set; } = false;

  // Keeps commands from interleaving with an in-flight save.
  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(BusyVisibility))]
  [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
  [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
  [NotifyCanExecuteChangedFor(nameof(RedoCommand))]
  [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
  [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
  [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
  public partial bool IsBusy { get; set; } = false;

  public Visibility BusyVisibility => IsBusy ? Visibility.Visible : Visibility.Collapsed;

  // Paste is enabled through the parsers paste uses, so an enabled Paste always does something.
  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(CanPasteValue))]
  [NotifyPropertyChangedFor(nameof(CanPasteVariables))]
  public partial string ClipboardText { get; set; } = string.Empty;

  public bool CanPasteValue => !string.IsNullOrWhiteSpace(ClipboardText);
  public bool CanPasteVariables => ClipboardFormatHelper.ParseMultiLine(ClipboardText).Count > 0;

  private bool CanSave() => HasPendingChanges && !IsBusy;
  private bool CanUndo() => CanUndoState && !IsBusy;
  private bool CanRedo() => CanRedoState && !IsBusy;
  private bool CanInteract() => !IsBusy;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(VolatileToggleGlyph))]
  [NotifyPropertyChangedFor(nameof(VolatileToggleTooltip))]
  public partial bool ShowVolatileVariables { get; set; } = false;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(SearchVisibility))]
  public partial bool IsSearchVisible { get; set; } = false;

  public Visibility SearchVisibility => IsSearchVisible ? Visibility.Visible : Visibility.Collapsed;

  [ObservableProperty]
  public partial string SearchText { get; set; } = string.Empty;

  partial void OnSearchTextChanged(string value) {
    SystemVariables.SearchText = value;
    UserVariables.SearchText = value;
  }

  public string VolatileToggleGlyph => ShowVolatileVariables ? Glyph.Hide : Glyph.View;

  public string VolatileToggleTooltip => Localize.Get(ShowVolatileVariables ? "HideVolatileTooltip" : "ShowVolatileTooltip");

  public string ExpandPathsIcon => ExpandAllPaths ? Glyph.ChevronUp : Glyph.ChevronDown;

  public string ExpandPathsTooltip => Localize.Get(ExpandAllPaths ? "CollapsePathsTooltip" : "ExpandPathsTooltip");

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(ExpandPathsIcon))]
  [NotifyPropertyChangedFor(nameof(ExpandPathsTooltip))]
  public partial bool ExpandAllPaths { get; set; } = false;

  [ObservableProperty]
  [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
  public partial bool CanUndoState { get; set; } = false;

  [ObservableProperty]
  [NotifyCanExecuteChangedFor(nameof(RedoCommand))]
  public partial bool CanRedoState { get; set; } = false;

  public MainWindowViewModel() : this(new EnvironmentService(), null!, new FileService(), new StateSnapshotService(), new UndoRedoService(), new ClipboardService(), new DialogService(null!)) {
  }

  public MainWindowViewModel(IEnvironmentService environmentService, Window window, IFileService fileService, IStateSnapshotService stateService, IUndoRedoService undoRedoService, IClipboardService clipboardService, IDialogService dialogService) {
    this.environmentService = environmentService;
    this.window = window;
    this.fileService = fileService;
    this.stateService = stateService;
    this.undoRedoService = undoRedoService;
    this.dialogService = dialogService;

    SystemVariables = new VariableScopeViewModel(VariableScope.System, environmentService, clipboardService, this);
    UserVariables = new VariableScopeViewModel(VariableScope.User, environmentService, clipboardService, this);

    LoadVariables();
  }

  partial void OnShowVolatileVariablesChanged(bool value) {
    SystemVariables.ShowVolatileVariables = value;
    UserVariables.ShowVolatileVariables = value;
    SystemVariables.UpdateFilteredVariables();
    UserVariables.UpdateFilteredVariables();
  }

  partial void OnExpandAllPathsChanged(bool value) {
    foreach (var variable in SystemVariables.Variables.Concat(UserVariables.Variables)) {
      if (variable.IsPathList) {
        variable.IsExpanded = value;
      }
    }
  }

  private IEnumerable<EnvironmentVariableModel> AllVariables() =>
    SystemVariables.GetAllVariables().Concat(UserVariables.GetAllVariables());

  private void LoadVariables() {
    SystemVariables.LoadFromRegistry();
    UserVariables.LoadFromRegistry();

    var allVariables = AllVariables();
    stateService.CaptureSnapshot(allVariables);
    undoRedoService.Reset(allVariables);
    CanUndoState = false;
    CanRedoState = false;

    HasPendingChanges = false;
  }

  public void BreakUndoCoalescing() => undoRedoService.BreakCoalescing();

  /// <summary>Runs a multi-item mutation as a single undo/dirty step.</summary>
  public void RunBatch(Action action) {
    isBatching = true;
    try {
      action();
    }
    finally {
      isBatching = false;
    }

    UpdatePendingChangesState();
  }

  public void UpdatePendingChangesState() {
    if (isBatching) {
      return;
    }

    var allVariables = AllVariables().ToList();
    var isDirty = stateService.IsDirty(allVariables);
    HasPendingChanges = isDirty;

    if (!isRestoringState) {
      undoRedoService.PushState(allVariables);
    }

    CanUndoState = undoRedoService.CanUndo;
    CanRedoState = undoRedoService.CanRedo;
  }

  [RelayCommand(CanExecute = nameof(CanInteract))]
  private async Task Import() {
    if (HasPendingChanges) {
      if (!await dialogService.ShowConfirmation(Localize.Get("ImportTitle"), Localize.Get("OverwriteUnsavedMessage"))) {
        return;
      }
    }

    var filePath = await dialogService.PickOpenFile(FileService.FileExtension);
    if (filePath == null) {
      return;
    }

    IsBusy = true;
    try {
      var importedVars = (await fileService.ImportFromFile(filePath)).ToList();

      // Volatile variables are not exported.
      var systemVolatile = SystemVariables.Variables
        .Where(v => v.Model.IsVolatile)
        .Select(v => v.Model);
      var userVolatile = UserVariables.Variables
        .Where(v => v.Model.IsVolatile)
        .Select(v => v.Model);

      var systemImported = new List<EnvironmentVariableModel>();
      systemImported.AddRange(importedVars.Where(v => v.Scope == VariableScope.System));
      systemImported.AddRange(systemVolatile);
      systemImported = [.. systemImported.OrderBy(v => v.Name)];

      var userImported = new List<EnvironmentVariableModel>();
      userImported.AddRange(importedVars.Where(v => v.Scope == VariableScope.User));
      userImported.AddRange(userVolatile);
      userImported = [.. userImported.OrderBy(v => v.Name)];

      isRestoringState = true;
      try {
        SystemVariables.RestoreFromVariables(systemImported);
        UserVariables.RestoreFromVariables(userImported);
      }
      finally {
        isRestoringState = false;
      }

      // Imported values are pending changes, so no snapshot.
      UpdatePendingChangesState();
    }
    finally {
      IsBusy = false;
    }
  }

  [RelayCommand(CanExecute = nameof(CanInteract))]
  private async Task Export() {
    var filePath = await dialogService.PickSaveFile(FileService.FileDescription, FileService.FileExtension, FileService.SuggestedFileName);
    if (filePath == null) {
      return;
    }

    IsBusy = true;
    try {
      var allVars = AllVariables().Where(v => !v.IsRemoved && !v.IsVolatile);
      await fileService.ExportToFile(filePath, allVars);
    }
    finally {
      IsBusy = false;
    }
  }

  [RelayCommand(CanExecute = nameof(CanInteract))]
  private async Task Refresh() {
    if (HasPendingChanges) {
      if (!await dialogService.ShowConfirmation(Localize.Get("RefreshTitle"), Localize.Get("OverwriteUnsavedMessage"))) {
        return;
      }
    }

    IsBusy = true;
    try {
      LoadVariables();
    }
    finally {
      IsBusy = false;
    }
  }

  [RelayCommand(CanExecute = nameof(CanSave))]
  private async Task Save() {
    var changedVars = stateService.GetChangedVariables(AllVariables()).ToList();
    var hasSystemChanges = changedVars.Any(v => v.Scope == VariableScope.System);
    var hasUserChanges = changedVars.Any(v => v.Scope == VariableScope.User);

    var scope = hasSystemChanges && hasUserChanges
      ? Localize.Get("ScopeSystemAndUser")
      : hasSystemChanges
        ? Localize.Get("ScopeSystem")
        : Localize.Get("ScopeUser");

    if (!await dialogService.ShowConfirmation(Localize.Get("SaveTitle"), string.Format(Localize.Get("SaveConfirmMessage"), scope))) {
      return;
    }

    IsBusy = true;
    Exception? error = null;
    try {
      await environmentService.SaveVariables(changedVars);

      SystemVariables.CleanupAfterSave();
      UserVariables.CleanupAfterSave();
      stateService.CaptureSnapshot(AllVariables());

      undoRedoService.PushState(AllVariables());
      undoRedoService.BreakCoalescing();
      CanUndoState = undoRedoService.CanUndo;
      CanRedoState = undoRedoService.CanRedo;
      HasPendingChanges = false;
    }
    catch (Exception ex) {
      error = ex;
    }
    finally {
      IsBusy = false;
    }

    if (error != null) {
      await dialogService.ShowError(Localize.Get("SaveErrorTitle"), Localize.Get("SaveErrorMessage"), error.Message);
    }
  }

  [RelayCommand]
  private void ToggleExpandAllPaths() => ExpandAllPaths = !ExpandAllPaths;

  [RelayCommand]
  private void ToggleShowVolatileVariables() => ShowVolatileVariables = !ShowVolatileVariables;

  [RelayCommand(CanExecute = nameof(CanUndoState))]
  private void Undo() {
    isRestoringState = true;
    try {
      var restoredState = undoRedoService.Undo();
      if (restoredState != null) {
        RestoreState(restoredState);
      }
    }
    finally {
      isRestoringState = false;
      UpdatePendingChangesState();
    }
  }

  [RelayCommand(CanExecute = nameof(CanRedoState))]
  private void Redo() {
    isRestoringState = true;
    try {
      var restoredState = undoRedoService.Redo();
      if (restoredState != null) {
        RestoreState(restoredState);
      }
    }
    finally {
      isRestoringState = false;
      UpdatePendingChangesState();
    }
  }

  private void RestoreState(IEnumerable<EnvironmentVariableModel> restoredVariables) {
    var restoredList = restoredVariables.ToList();
    var systemRestoredVars = restoredList.Where(v => v.Scope == VariableScope.System).ToList();
    var userRestoredVars = restoredList.Where(v => v.Scope == VariableScope.User).ToList();

    var systemChanged = HasScopeChanged(SystemVariables, systemRestoredVars);
    var userChanged = HasScopeChanged(UserVariables, userRestoredVars);

    if (systemChanged) {
      RestoreScopeVariables(SystemVariables, systemRestoredVars);
    }

    if (userChanged) {
      RestoreScopeVariables(UserVariables, userRestoredVars);
    }
  }

  private static bool HasScopeChanged(VariableScopeViewModel scopeViewModel, List<EnvironmentVariableModel> restoredVariables) {
    var currentVariables = scopeViewModel.Variables.Select(v => v.Model).ToList();

    if (currentVariables.Count != restoredVariables.Count) {
      return true;
    }

    // Both are sorted by name.
    for (var i = 0; i < currentVariables.Count; i++) {
      if (!AreVariablesEqual(currentVariables[i], restoredVariables[i])) {
        return true;
      }
    }

    return false;
  }

  private static bool AreVariablesEqual(EnvironmentVariableModel a, EnvironmentVariableModel b) =>
    string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase) &&
    a.Data == b.Data &&
    a.Type == b.Type &&
    a.IsAdded == b.IsAdded &&
    a.IsRemoved == b.IsRemoved &&
    a.IsVolatile == b.IsVolatile;

  private static void RestoreScopeVariables(VariableScopeViewModel scopeViewModel, List<EnvironmentVariableModel> restoredVariables) =>
    scopeViewModel.RestoreFromVariables(restoredVariables);

  [RelayCommand]
  private async Task About() {
    var assembly = Assembly.GetExecutingAssembly();
    var product = assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? string.Empty;
    var description = assembly.GetCustomAttribute<AssemblyDescriptionAttribute>()?.Description ?? string.Empty;
    // AssemblyVersion drops the prerelease suffix; the SDK appends +<commit> to InformationalVersion.
    var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
    var version = informational.Split('+')[0];

    var productValue = DialogHelper.CreateDialogValue(product);
    productValue.Name = "ProductText";

    var productGrid = DialogHelper.CreateLabelValueGrid(Localize.Get("AboutProductLabel"), productValue);
    var descriptionGrid = DialogHelper.CreateLabelValueGrid(Localize.Get("AboutDescriptionLabel"), DialogHelper.CreateDialogValue(description, VerticalAlignment.Top), labelAlignment: VerticalAlignment.Top);
    var versionGrid = DialogHelper.CreateLabelValueGrid(Localize.Get("AboutVersionLabel"), DialogHelper.CreateDialogValue(version));

    var llmCredit = Localize.Get("AboutCreditText");
    var creditsGrid = DialogHelper.CreateLabelValueGrid(Localize.Get("AboutCreditLabel"), DialogHelper.CreateDialogValue(llmCredit, VerticalAlignment.Top), labelAlignment: VerticalAlignment.Top);

    var contentPanel = DialogHelper.CreateDialogPanel([
      productGrid,
      descriptionGrid,
      versionGrid,
      creditsGrid,
    ]);

    var contentDialog = DialogHelper.CreateStandardDialog(window.Content.XamlRoot, Localize.Get("AboutTitle"), contentPanel, closeButtonText: Localize.Get("CloseButton"));

    contentDialog.Opened += (s, e) => {
      if (contentPanel.FindName("ProductText") is TextBlock prodText) {
        prodText.Focus(FocusState.Programmatic);
      }
    };

    await contentDialog.ShowAsync();
  }
}
