using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Win32;

using WinEnvEdit.Core.Constants;
using WinEnvEdit.Core.Helpers;
using WinEnvEdit.Core.Models;
using WinEnvEdit.Core.Validators;
using WinEnvEdit.Helpers;
using WinEnvEdit.Services;

using WinRT;

namespace WinEnvEdit.ViewModels;

[GeneratedBindableCustomProperty]
public partial class VariableViewModel : ObservableObject {
  private readonly IClipboardService clipboardService;
  private readonly Action<VariableViewModel>? deleteCallback;
  private readonly Action? changeCallback;
  private bool isParsing;
  private bool isSyncingFromPaths;
  private bool isReordering;

  [ObservableProperty]
  public partial string Name { get; set; } = string.Empty;

  [ObservableProperty]
  public partial string Data { get; set; } = string.Empty;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(ShowReadOnly))]
  [NotifyPropertyChangedFor(nameof(ShowEditable))]
  public partial bool IsLocked { get; private set; } = false;

  public bool VisualIsLocked => IsLocked;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(ShowPathList))]
  [NotifyPropertyChangedFor(nameof(ShowReadOnly))]
  [NotifyPropertyChangedFor(nameof(ShowEditable))]
  public partial bool IsPathList { get; set; } = false;

  public bool ShowPathList => IsPathList;
  public bool ShowReadOnly => !IsPathList && IsLocked;
  public bool ShowEditable => !IsPathList && !IsLocked;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(ExpandTooltip))]
  public partial bool IsExpanded { get; set; } = false;

  public string ExpandTooltip => Localize.Get(IsExpanded ? "CollapseTooltip" : "ExpandTooltip");

  public static string IconGlyph => Glyph.Remove;

  [ObservableProperty]
  public partial string DataErrorMessage { get; set; } = string.Empty;

  public bool HasDataError => !string.IsNullOrEmpty(DataErrorMessage);

  [ObservableProperty]
  public partial ObservableCollection<PathItemViewModel> PathItems { get; set; }

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(HasInvalidPath))]
  public partial bool DataPathExists { get; set; } = true;

  public bool HasInvalidPath => IsPathList
    ? PathItems.Any(p => !p.Exists)
    : !DataPathExists;

  public void UpdateDataPathExists() =>
    DataPathExists = !VariableValidator.LooksLikePath(Data) || VariableValidator.IsValidPath(Data);

  public EnvironmentVariableModel Model { get; init; }

  public IRelayCommand ToggleExpandCommand { get; }
  public IRelayCommand AddPathCommand { get; }
  public IRelayCommand RemoveCommand { get; }
  public IRelayCommand ToggleTypeCommand { get; }
  public IRelayCommand CopyDataCommand { get; }
  public IAsyncRelayCommand PasteDataCommand { get; }

  public VariableViewModel(EnvironmentVariableModel model, IClipboardService clipboardService, Action<VariableViewModel>? deleteCallback = null, Action? changeCallback = null) {
    Model = model;
    this.clipboardService = clipboardService;
    this.deleteCallback = deleteCallback;
    this.changeCallback = changeCallback;
    ToggleExpandCommand = new RelayCommand(ToggleExpand);
    AddPathCommand = new RelayCommand(AddPath);
    RemoveCommand = new RelayCommand(Remove);
    ToggleTypeCommand = new RelayCommand(ToggleType);
    CopyDataCommand = new RelayCommand(CopyData);
    PasteDataCommand = new AsyncRelayCommand(PasteData);
    Name = model.Name;
    Data = model.Data;
    UpdateIsLocked();
    IsPathList = model.Type == RegistryValueKind.ExpandString;
    PathItems = [];

    if (IsPathList) {
      // Before parsing, so parsed items get PropertyChanged subscribed.
      PathItems.CollectionChanged += OnPathItemsCollectionChanged;
      ParsePathsFromData();
    }
    else {
      UpdateDataPathExists();
    }
  }

  private void OnPathItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
    if (e.OldItems != null) {
      foreach (PathItemViewModel item in e.OldItems) {
        item.PropertyChanged -= OnPathItemPropertyChanged;
      }
    }

    if (e.NewItems != null) {
      foreach (PathItemViewModel item in e.NewItems) {
        item.PropertyChanged += OnPathItemPropertyChanged;
      }
    }

    // A reorder is a Remove+Insert pair; syncing on the Remove would record the path missing as an undo step.
    if (!isParsing && !isReordering) {
      SyncDataFromPaths();
      changeCallback?.Invoke();
    }

    OnPropertyChanged(nameof(HasInvalidPath));
  }

  public void BeginPathReorder() => isReordering = true;

  public void EndPathReorder() {
    if (!isReordering) {
      return;
    }

    isReordering = false;
    SyncDataFromPaths();
    changeCallback?.Invoke();
    OnPropertyChanged(nameof(HasInvalidPath));
  }

  private void OnPathItemPropertyChanged(object? sender, PropertyChangedEventArgs e) {
    if (e.PropertyName == nameof(PathItemViewModel.Exists)) {
      OnPropertyChanged(nameof(HasInvalidPath));
    }
  }

  private void UpdateIsLocked() => IsLocked = Model.IsVolatile;

  partial void OnNameChanged(string value) {
    Model.Name = value;
    changeCallback?.Invoke();
  }

  partial void OnDataChanged(string value) {
    var result = VariableValidator.ValidateData(value);
    DataErrorMessage = result.IsValid ? string.Empty : result.ErrorMessage;
    Model.Data = value;
    changeCallback?.Invoke();

    if (IsPathList && !isSyncingFromPaths) {
      RefreshPathsFromData();
    }
    else if (!IsPathList) {
      UpdateDataPathExists();
    }
  }

  private void ToggleExpand() {
    IsExpanded = !IsExpanded;
    if (IsExpanded && IsPathList) {
      ParsePathsFromData();
    }
  }

  private void AddPath() =>
    PathItems.Add(new PathItemViewModel(string.Empty, this));

  public void RemovePath(PathItemViewModel pathItem) =>
    PathItems.Remove(pathItem);

  private void Remove() {
    deleteCallback?.Invoke(this);
    changeCallback?.Invoke();
  }

  private void ToggleType() {
    if (IsLocked) {
      return;
    }

    Model.Type = Model.Type == RegistryValueKind.String
      ? RegistryValueKind.ExpandString
      : RegistryValueKind.String;

    var newIsPathList = Model.Type == RegistryValueKind.ExpandString;

    if (newIsPathList != IsPathList) {
      if (newIsPathList) {
        PathItems.CollectionChanged += OnPathItemsCollectionChanged;
        ParsePathsFromData();
      }
      else {
        PathItems.CollectionChanged -= OnPathItemsCollectionChanged;
        PathItems.Clear();
      }

      IsPathList = newIsPathList;
    }

    changeCallback?.Invoke();
  }

  private void CopyData() {
    var text = $"{Name}={Data}";
    clipboardService.SetText(text);
  }

  private async Task PasteData() {
    var clipboardText = await clipboardService.GetText();
    if (string.IsNullOrWhiteSpace(clipboardText)) {
      return;
    }

    var (_, value) = ClipboardFormatHelper.ParseSingleLine(clipboardText);
    Data = value;
  }

  private void ParsePathsFromData() {
    isParsing = true;
    try {
      PathItems.Clear();
      if (string.IsNullOrWhiteSpace(Data)) {
        return;
      }

      var paths = PathListHelper.SplitPathList(Data);
      foreach (var path in paths) {
        PathItems.Add(new PathItemViewModel(path, this));
      }

      UpdateAllPathExists();
    }
    finally {
      isParsing = false;
    }
  }

  public void SyncDataFromPaths() {
    isSyncingFromPaths = true;
    try {
      Data = PathListHelper.JoinPathList(PathItems.Select(p => p.PathValue));
      Model.Data = Data;
    }
    finally {
      isSyncingFromPaths = false;
    }
  }

  public void RefreshPathsFromData() {
    if (!IsPathList) {
      return;
    }

    var newPaths = PathListHelper.SplitPathList(Data);

    for (var i = 0; i < newPaths.Count; i++) {
      if (i < PathItems.Count) {
        if (PathItems[i].PathValue != newPaths[i]) {
          PathItems[i].PathValue = newPaths[i];
        }
        else {
          // The file system may have changed.
          PathItems[i].UpdateExists();
        }
      }
      else {
        PathItems.Add(new PathItemViewModel(newPaths[i], this));
      }
    }

    while (PathItems.Count > newPaths.Count) {
      PathItems.RemoveAt(PathItems.Count - 1);
    }

    UpdateAllPathExists();
  }

  /// <summary>In place, so the card and its path rows are not rebuilt, which flickers.</summary>
  public void UpdateFrom(EnvironmentVariableModel source) {
    // IsVolatile is init-only; the caller reuses this VM only when it matches.
    Model.IsAdded = source.IsAdded;
    Model.IsRemoved = source.IsRemoved;
    Model.Type = source.Type;
    UpdateIsLocked();

    if (Name != source.Name) {
      Name = source.Name;
    }

    var newIsPathList = source.Type == RegistryValueKind.ExpandString;
    if (newIsPathList != IsPathList) {
      // In place, as ToggleType does, so the expanded state survives.
      if (Data != source.Data) {
        Data = source.Data;
      }

      if (newIsPathList) {
        PathItems.CollectionChanged += OnPathItemsCollectionChanged;
        ParsePathsFromData();
      }
      else {
        PathItems.CollectionChanged -= OnPathItemsCollectionChanged;
        PathItems.Clear();
      }

      IsPathList = newIsPathList;
      return;
    }

    if (Data != source.Data) {
      Data = source.Data;
    }
    else if (IsPathList) {
      RefreshPathsFromData(); // re-checks per-row existence
    }
    else {
      UpdateDataPathExists();
    }
  }

  private void UpdateAllPathExists() {
    foreach (var pathItem in PathItems) {
      pathItem.UpdateExists();
    }
  }
}
