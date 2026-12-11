// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.ViewModels;

using System.Collections.ObjectModel;
using System.IO.Abstractions;
using System.Security;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private const string ImageSwitchBlockedMessage =
        "Finish the polygon with Enter, or cancel it with Esc, before switching images.";

    private readonly IFileSystem fileSystem;
    private readonly ProjectHistory history;
    private readonly object imageLoadGate = new();
    private IFileDialogService? dialogs;
    private IUserInteractionService? ui;
    private string? loadedBitmapPath;
    private string? loadingBitmapPath;
    private string? loadingStatusText;
    private string? imageLoadError;
    private PendingImageEdit? pendingImageEdit;
    private ProjectSnapshot? pendingFullBeforeEdit;
    private CancellationTokenSource? busyCts;
    private CancellationTokenSource? imageLoadCts;
    private CancellationTokenSource? imageLoadCtsCanceling;
    private CancellationTokenSource? imageLoadCtsDisposeAfterCancel;
    private CancellationTokenSource? missingCheckCts;
    private long imageLoadVersion;
    private Task currentImageLoadTask = Task.CompletedTask;
    private Task missingCheckTask = Task.CompletedTask;
    private bool restoring;
    private bool disposed;
    private bool closeAfterFileOperation;
    private ImageRowViewModel? selectedRow;

    public AnnotationProject Project { get; } = new();

    public MainViewModel(IFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        this.fileSystem = fileSystem;
        this.history = new ProjectHistory(this.Project);
    }

    public ObservableCollection<ImageRowViewModel> ImageRows { get; } = new();

    public ObservableCollection<LabelClass> Classes { get; } = new();

    public ObservableCollection<Annotation> CurrentAnnotations { get; } = new();

    public Func<bool>? AllowImageSwitch { get; set; }

    internal Func<Stream, Bitmap> DecodeBitmap { get; set; } = static stream => new Bitmap(stream);

    public ImageRowViewModel? SelectedRow
    {
        get => this.selectedRow;
        set
        {
            if (EqualityComparer<ImageRowViewModel?>.Default.Equals(this.selectedRow, value))
            {
                return;
            }

            if (this.IsBusy)
            {
                this.OnPropertyChanged(nameof(this.SelectedRow));
                return;
            }

            if (this.WouldLeaveImage(value) && !this.CanLeaveImage())
            {
                this.RejectImageSwitch();
                return;
            }

            this.selectedRow = value;
            this.OnPropertyChanged(nameof(this.SelectedRow));
            this.HandleSelectedRowChanged();
        }
    }

    [ObservableProperty]
    private Bitmap? currentBitmap;
    [ObservableProperty]
    private int selectedClassId;
    [ObservableProperty]
    private LabelClass? selectedClassItem;
    [ObservableProperty]
    private EditorTool currentTool = EditorTool.Box;
    [ObservableProperty]
    private Annotation? selectedAnnotation;
    [ObservableProperty]
    private string statusText = "Ready";
    [ObservableProperty]
    private string? projectFilePath;
    [ObservableProperty]
    private string? classesFilePath;
    [ObservableProperty]
    private bool isDirty;
    [ObservableProperty]
    private bool hasCurrentImage;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyPropertyChangedFor(nameof(ShowProgressIndicator))]
    [NotifyPropertyChangedFor(nameof(ShowIndeterminateProgress))]
    private bool isBusy;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowIndeterminateProgress))]
    private bool isBusyIndeterminate;
    [ObservableProperty]
    private double busyProgress;
    [ObservableProperty]
    private bool canCancelBusyOperation;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowProgressIndicator))]
    [NotifyPropertyChangedFor(nameof(ShowIndeterminateProgress))]
    private bool isLoadingImage;

    public bool IsNotBusy => !this.IsBusy;

    public bool ShowProgressIndicator => this.IsBusy || this.IsLoadingImage;

    public bool ShowIndeterminateProgress => this.IsBusy ? this.IsBusyIndeterminate : this.IsLoadingImage;

    public void AttachServices(IFileDialogService dialogs, IUserInteractionService ui)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(ui);
        this.dialogs = dialogs;
        this.ui = ui;
    }

    internal void DetachServices(IFileDialogService? dialogs, IUserInteractionService? ui)
    {
        if (dialogs is not null && ReferenceEquals(this.dialogs, dialogs))
        {
            this.dialogs = null;
        }

        if (ui is not null && ReferenceEquals(this.ui, ui))
        {
            this.ui = null;
        }
    }

    public void Dispose()
    {
        this.Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (this.disposed)
        {
            return;
        }

        this.disposed = true;

        if (disposing)
        {
            this.CancelPendingImageLoad();
            this.CancelMissingCheck();
            try
            {
                this.busyCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // RunBusyAsync already disposed the operation token source.
            }

            this.dialogs = null;
            this.ui = null;
            this.AllowImageSwitch = null;
            this.ClearCurrentBitmap();
        }
    }

    internal ProjectHistory History => this.history;

    internal Task WaitForImageLoadAsync() => this.currentImageLoadTask;

    internal Task WaitForMissingCheckAsync() => this.missingCheckTask;

    public Task RefreshMissingAsync() =>
        this.StartCheckMissingRows(this.ImageRows.ToList(), cancelPrevious: true);

    private void HandleSelectedRowChanged()
    {
        this.CancelAnnotationEdit();
        this.SelectedAnnotation = null;
        this.RefreshCurrentAnnotations();
        this.StartLoadCurrentImage();
        this.RemoveSelectedImageCommand.NotifyCanExecuteChanged();
    }

    public bool CanSwitchImage => this.CanLeaveImage();

    public bool CanUseDrawingTool => this.HasCurrentImage && this.CanLeaveImage();

    public void RefreshImageSwitchLock()
    {
        this.OnPropertyChanged(nameof(this.CanSwitchImage));
        this.OnPropertyChanged(nameof(this.CanUseDrawingTool));
        this.UndoCommand.NotifyCanExecuteChanged();
        this.RedoCommand.NotifyCanExecuteChanged();
        this.PreviousImageCommand.NotifyCanExecuteChanged();
        this.NextImageCommand.NotifyCanExecuteChanged();
        this.RemoveSelectedImageCommand.NotifyCanExecuteChanged();
        this.LoadProjectCommand.NotifyCanExecuteChanged();
        this.ImportYoloCommand.NotifyCanExecuteChanged();
        this.OpenFilesCommand.NotifyCanExecuteChanged();
        this.OpenFolderCommand.NotifyCanExecuteChanged();
        this.SaveProjectCommand.NotifyCanExecuteChanged();
        this.SaveProjectAsCommand.NotifyCanExecuteChanged();
        this.ExportYoloCommand.NotifyCanExecuteChanged();
        this.SaveClassesCommand.NotifyCanExecuteChanged();
        this.LoadClassesCommand.NotifyCanExecuteChanged();
        this.ShowManualCommand.NotifyCanExecuteChanged();
        this.EditClassesCommand.NotifyCanExecuteChanged();
        this.AddClassCommand.NotifyCanExecuteChanged();
        this.DeleteSelectedAnnotationCommand.NotifyCanExecuteChanged();
        this.CancelBusyOperationCommand.NotifyCanExecuteChanged();
    }

    private bool CanLeaveImage() => !this.IsBusy && this.AllowImageSwitch?.Invoke() != false;

    private bool WouldLeaveImage(ImageRowViewModel? value)
    {
        if (this.selectedRow is null)
        {
            return false;
        }

        return !string.Equals(
            this.selectedRow.Item.AbsolutePath,
            value?.Item.AbsolutePath,
            PathComparison);
    }

    private void RejectImageSwitch()
    {
        this.StatusText = ImageSwitchBlockedMessage;
        this.OnPropertyChanged(nameof(this.SelectedRow));
    }

    partial void OnSelectedClassItemChanged(LabelClass? value)
    {
        if (value is not null)
        {
            this.SelectedClassId = value.Id;
        }
    }

    partial void OnSelectedClassIdChanged(int value)
    {
        if (this.SelectedClassItem?.Id != value)
        {
            this.SelectedClassItem = this.Classes.FirstOrDefault(c => c.Id == value);
        }

        this.EnsureDefaultClass();
    }

    partial void OnSelectedAnnotationChanged(Annotation? value) =>
        this.DeleteSelectedAnnotationCommand.NotifyCanExecuteChanged();

    partial void OnHasCurrentImageChanged(bool value) =>
        this.OnPropertyChanged(nameof(this.CanUseDrawingTool));

    partial void OnProjectFilePathChanged(string? value) =>
        this.history.SetCurrentProjectFilePath(value);

    partial void OnIsDirtyChanged(bool value) =>
        this.SaveProjectCommand.NotifyCanExecuteChanged();

    partial void OnIsBusyChanged(bool value) =>
        this.RefreshImageSwitchLock();

    partial void OnCanCancelBusyOperationChanged(bool value) =>
        this.CancelBusyOperationCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanCancelBusyOperation))]
    private void CancelBusyOperation()
    {
        this.busyCts?.Cancel();
        this.CanCancelBusyOperation = false;
    }

    public void RequestCloseWhileBusy()
    {
        if (!this.IsBusy)
        {
            return;
        }

        if (this.closeAfterFileOperation)
        {
            this.StatusText = "Cancelling operation…";
            return;
        }

        if (this.CanCancelBusyOperation)
        {
            this.closeAfterFileOperation = true;
            this.CancelBusyOperation();
            this.StatusText = "Cancelling operation…";
            return;
        }

        if (this.busyCts?.IsCancellationRequested == true)
        {
            this.closeAfterFileOperation = true;
            this.StatusText = "Cancelling operation…";
            return;
        }

        this.StatusText = "Operation in progress…";
    }

    public event EventHandler? CloseRequested;

    public void MarkProjectClean()
    {
        this.history.MarkProjectClean();
        this.OnHistoryChanged();
    }

    public void BeginAnnotationEdit()
    {
        this.Project.Classes = this.Classes.ToList();
        this.pendingImageEdit = null;
        this.pendingFullBeforeEdit = null;

        if (this.SelectedRow is { } row)
        {
            var imageIndex = this.Project.Images.IndexOf(row.Item);
            if (imageIndex >= 0)
            {
                var currentImages = this.history.CurrentSnapshot.Images;
                var beforeImage = imageIndex < currentImages.Length && currentImages[imageIndex].Matches(row.Item)
                    ? currentImages[imageIndex]
                    : ImageSnapshot.From(row.Item);
                this.pendingImageEdit = new PendingImageEdit(imageIndex, row.Item, beforeImage);
                return;
            }
        }

        this.pendingFullBeforeEdit = ProjectSnapshot.Capture(this.Project, this.history.CurrentSnapshot);
    }

    public void CommitAnnotationEdit()
    {
        var imageEdit = this.pendingImageEdit;
        var fullBefore = this.pendingFullBeforeEdit;
        this.pendingImageEdit = null;
        this.pendingFullBeforeEdit = null;

        if (imageEdit is null && fullBefore is null)
        {
            return;
        }

        this.Project.Classes = this.Classes.ToList();
        if (imageEdit is not null)
        {
            if (imageEdit.ImageIndex < this.Project.Images.Count
                && ReferenceEquals(this.Project.Images[imageEdit.ImageIndex], imageEdit.Image))
            {
                if (!imageEdit.BeforeSnapshot.Matches(imageEdit.Image))
                {
                    var afterImage = ImageSnapshot.From(imageEdit.Image);
                    this.history.CommitImageEdit(imageEdit.ImageIndex, imageEdit.BeforeSnapshot, afterImage, this.Project);
                }
            }
            else
            {
                var current = this.history.CurrentSnapshot;
                var fallbackBefore = imageEdit.ImageIndex < current.Images.Length
                    && string.Equals(current.Images[imageEdit.ImageIndex].AbsolutePath, imageEdit.BeforeSnapshot.AbsolutePath, StringComparison.Ordinal)
                    ? current.WithImage(imageEdit.ImageIndex, imageEdit.BeforeSnapshot)
                    : current;
                this.history.CommitBeforeAndAfterSnapshot(fallbackBefore, this.Project);
            }
        }
        else if (fullBefore is not null)
        {
            this.history.CommitBeforeAndAfterSnapshot(fullBefore, this.Project);
        }

        this.OnHistoryChanged();
    }

    public void CancelAnnotationEdit()
    {
        this.pendingImageEdit = null;
        this.pendingFullBeforeEdit = null;
    }

    private bool CanUndo() => this.history.CanUndo && this.CanLeaveImage();

    private bool CanRedo() => this.history.CanRedo && this.CanLeaveImage();

    private bool Edit(Action action)
    {
        if (this.history.IsSuppressed)
        {
            action();
            return false;
        }

        this.history.BeginBatch();
        var changed = false;
        try
        {
            action();
        }
        finally
        {
            this.Project.Classes = this.Classes.ToList();
            changed = this.history.EndBatch(this.Project);
            this.OnHistoryChanged();
        }

        return changed;
    }

    private void OnHistoryChanged()
    {
        this.IsDirty = this.history.IsProjectDirty;
        this.UndoCommand.NotifyCanExecuteChanged();
        this.RedoCommand.NotifyCanExecuteChanged();
        this.SaveClassesCommand.NotifyCanExecuteChanged();
        this.LoadClassesCommand.NotifyCanExecuteChanged();
    }

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private void RestoreSnapshot(ProjectSnapshot snapshot)
    {
        this.CancelAnnotationEdit();
        var path = this.SelectedRow?.Item.AbsolutePath;
        var annId = this.SelectedAnnotation?.Id;
        this.restoring = true;
        this.history.IsSuppressed = true;
        try
        {
            this.Project.Version = snapshot.Version;
            if (!snapshot.ClassesMatch(this.Classes) || !snapshot.ClassesMatch(this.Project.Classes))
            {
                this.Project.Classes.Clear();
                this.Project.Classes.AddRange(snapshot.CloneClasses());
                this.SyncClasses(ensureDefaultClass: false);
            }

            if (this.HasMatchingImageOrder(snapshot))
            {
                var selectedRowUpdated = false;
                for (var i = 0; i < snapshot.Images.Length; i++)
                {
                    var snapImg = snapshot.Images[i];
                    if (!snapImg.Matches(this.Project.Images[i]))
                    {
                        var restoredItem = snapImg.ToMutable();
                        this.Project.Images[i] = restoredItem;
                        this.ImageRows[i].ReplaceItem(restoredItem);
                        if (ReferenceEquals(this.SelectedRow, this.ImageRows[i]))
                        {
                            selectedRowUpdated = true;
                        }
                    }
                }

                if (this.SelectedRow is null && this.ImageRows.Count > 0)
                {
                    this.SelectedRow = this.ImageRows[0];
                }
                else if (selectedRowUpdated)
                {
                    this.RefreshCurrentAnnotations();
                }

                if (annId is Guid id)
                {
                    this.SelectedAnnotation = this.CurrentAnnotations.FirstOrDefault(a => a.Id == id);
                }

                this.UpdateStatus();
            }
            else
            {
                var previousPaths = this.Project.Images
                    .Select(i => i.AbsolutePath)
                    .ToHashSet(PathComparer);
                var existingByPath = new Dictionary<string, ImageItem>(this.Project.Images.Count, StringComparer.Ordinal);
                foreach (var existing in this.Project.Images)
                {
                    existingByPath.TryAdd(existing.AbsolutePath, existing);
                }

                this.Project.Images.Clear();
                foreach (var snapImg in snapshot.Images)
                {
                    if (existingByPath.Remove(snapImg.AbsolutePath, out var existing) && snapImg.Matches(existing))
                    {
                        this.Project.Images.Add(existing);
                    }
                    else
                    {
                        this.Project.Images.Add(snapImg.ToMutable());
                    }
                }

                ImageRowViewModel? restored = null;
                this.SyncImages(rows =>
                {
                    restored = rows.FirstOrDefault(r => !previousPaths.Contains(r.Item.AbsolutePath));
                    return restored ?? (path is not null
                        ? rows.FirstOrDefault(r => string.Equals(r.Item.AbsolutePath, path, PathComparison))
                        : null);
                });

                if (restored is null && annId is Guid id)
                {
                    this.SelectedAnnotation = this.CurrentAnnotations.FirstOrDefault(a => a.Id == id);
                }
            }
        }
        finally
        {
            this.history.IsSuppressed = false;
            this.restoring = false;
        }

        this.OnHistoryChanged();
        this.NotifyImageCountCommands();
    }

    private bool HasMatchingImageOrder(ProjectSnapshot snapshot)
    {
        if (this.Project.Images.Count != snapshot.Images.Length
            || this.ImageRows.Count != snapshot.Images.Length)
        {
            return false;
        }

        for (var i = 0; i < snapshot.Images.Length; i++)
        {
            var expectedPath = snapshot.Images[i].AbsolutePath;
            if (!string.Equals(this.Project.Images[i].AbsolutePath, expectedPath, StringComparison.Ordinal)
                || !string.Equals(this.ImageRows[i].Item.AbsolutePath, expectedPath, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (!this.CanLeaveImage())
        {
            return;
        }

        var restored = this.history.TryUndoSnapshot();
        if (restored is { } step)
        {
            this.ApplyHistoryStep(step);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (!this.CanLeaveImage())
        {
            return;
        }

        var restored = this.history.TryRedoSnapshot();
        if (restored is { } step)
        {
            this.ApplyHistoryStep(step);
        }
    }

    private void ApplyHistoryStep((ProjectSnapshot Snapshot, bool RestoresProjectFilePath, string? ProjectFilePath) step)
    {
        this.RestoreSnapshot(step.Snapshot);
        if (step.RestoresProjectFilePath)
        {
            this.ProjectFilePath = step.ProjectFilePath;
        }
    }

    private bool CanSaveProject() => this.IsDirty && this.CanLeaveImage();

    private bool CanExportYolo() => this.Project.Images.Count > 0 && this.CanLeaveImage();

    private bool CanSaveClasses() => this.Classes.Count > 0 && this.CanLeaveImage();

    private bool CanLoadClasses() =>
        this.CanLeaveImage() && !this.Project.Images.Any(i => i.Annotations.Count > 0);

    private bool CanDeleteSelectedAnnotation() =>
        this.SelectedAnnotation is not null && this.CanLeaveImage();

    private bool CanStepImage() => this.ImageRows.Count > 1 && this.CanLeaveImage();

    private bool CanRemoveSelectedImage() => this.SelectedRow is not null && this.CanLeaveImage();

    private void NotifyImageCountCommands()
    {
        this.ExportYoloCommand.NotifyCanExecuteChanged();
        this.PreviousImageCommand.NotifyCanExecuteChanged();
        this.NextImageCommand.NotifyCanExecuteChanged();
        this.RemoveSelectedImageCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private void ShowManual() => this.ShowManualRequested?.Invoke(this, EventArgs.Empty);

    public event EventHandler? ShowManualRequested;

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private void EditClasses() => this.EditClassesRequested?.Invoke(this, EventArgs.Empty);

    public event EventHandler? EditClassesRequested;

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private async Task OpenFilesAsync()
    {
        if (!this.CanLeaveImage() || this.dialogs is null)
        {
            return;
        }

        await this.RunFileOperationAsync("Could not open files", "Open files failed", "Open files cancelled", async () =>
        {
            var picked = await this.dialogs.PickImageFilesAsync();
            if (picked.Count == 0)
            {
                return;
            }

            var files = ImageFileScanner.FromFiles(this.fileSystem, picked).ToList();
            this.AddImages(files);
        });
    }

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private async Task OpenFolderAsync()
    {
        if (!this.CanLeaveImage() || this.dialogs is null)
        {
            return;
        }

        await this.RunFileOperationAsync("Could not open folder", "Open folder failed", "Open folder cancelled", async () =>
        {
            var folder = await this.dialogs.PickFolderAsync();
            if (folder is null)
            {
                return;
            }

            var (completed, files) = await this.RunBusyAsync(
                "Scanning folder...",
                cancellable: true,
                (_, ct) => Task.Run(() => ImageFileScanner.FromFolder(this.fileSystem, folder, ct).ToList(), ct));
            if (completed && files is not null)
            {
                this.AddImages(files);
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanRemoveSelectedImage))]
    private async Task RemoveSelectedImageAsync()
    {
        if (!this.CanLeaveImage())
        {
            return;
        }

        if (this.ui is null || this.SelectedRow is null)
        {
            return;
        }

        var row = this.SelectedRow;
        var display = row.Display;
        var ok = await this.ui.ConfirmAsync(
            "Remove image",
            $"Remove \"{display}\" from the project? The file on disk is kept; annotations on this image are removed from the project.");
        if (!ok)
        {
            return;
        }

        if (!this.CanLeaveImage())
        {
            return;
        }

        var idx = this.ImageRows.IndexOf(row);
        if (idx < 0)
        {
            return;
        }

        this.Edit(() =>
        {
            this.Project.Images.Remove(row.Item);
            this.ImageRows.Remove(row);
            this.SelectedRow = this.ImageRows.Count > 0
                ? this.ImageRows[Math.Min(idx, this.ImageRows.Count - 1)]
                : null;
        });
        this.NotifyImageCountCommands();
        this.UpdateStatus();
    }

    [RelayCommand(CanExecute = nameof(CanSaveProject))]
    private Task SaveProjectAsync() =>
        this.CanSaveProject() ? this.SaveProjectCoreAsync(forcePrompt: false) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private Task SaveProjectAsAsync() =>
        this.CanLeaveImage() ? this.SaveProjectCoreAsync(forcePrompt: true) : Task.CompletedTask;

    public async Task<bool> ConfirmDiscardOrSaveAsync(string actionTitle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actionTitle);
        if (!this.IsDirty || this.ui is null)
        {
            return true;
        }

        var choice = await this.ui.ConfirmUnsavedChangesAsync(
            actionTitle,
            "You have unsaved project changes. Do you want to save before continuing?");
        return choice switch
        {
            UnsavedChangesChoice.Discard => true,
            UnsavedChangesChoice.Save => await this.SaveProjectCoreAsync(),
            _ => false,
        };
    }

    private async Task<bool> SaveProjectCoreAsync(bool forcePrompt = false)
    {
        if (this.dialogs is null || this.IsBusy)
        {
            return false;
        }

        var saved = false;
        await this.RunFileOperationAsync("Could not save project", "Save project failed", "Save project cancelled", async () =>
        {
            string? targetPath;
            if (!forcePrompt && !string.IsNullOrWhiteSpace(this.ProjectFilePath))
            {
                targetPath = this.ProjectFilePath;
            }
            else
            {
                var baseName = FileFormat.SuggestedBaseName(this.ProjectFilePath, "untitled", FileFormat.ProjectExtension);
                targetPath = await this.dialogs.SaveProjectPathAsync(baseName, this.ProjectFilePath);
                if (targetPath is null)
                {
                    return;
                }
            }

            this.Project.Classes = this.Classes.ToList();
            var snapshot = ProjectStore.Clone(this.Project);
            var (completed, _) = await this.RunBusyAsync(
                "Saving project...",
                cancellable: false,
                (_, ct) => Task.Run(() => ProjectStore.Save(this.fileSystem, snapshot, targetPath, ct), ct));
            if (!completed)
            {
                return;
            }

            this.ProjectFilePath = targetPath;
            this.StatusText = $"Saved {targetPath}";
            this.MarkProjectClean();
            saved = true;
        });

        return saved;
    }

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private async Task LoadProjectAsync()
    {
        if (!this.CanLeaveImage() || this.dialogs is null || this.ui is null)
        {
            return;
        }

        if (!await this.ConfirmDiscardOrSaveAsync("Load project"))
        {
            return;
        }

        await this.RunFileOperationAsync("Could not load project", "Load project failed", "Load project cancelled", async () =>
        {
            var path = await this.dialogs.LoadProjectPathAsync(this.ProjectFilePath);
            if (path is null)
            {
                return;
            }

            var (completed, loadedResult) = await this.RunBusyAsync(
                "Loading project...",
                cancellable: true,
                (progress, ct) => Task.Run(() => ProjectStore.Load(this.fileSystem, path, progress, ct), ct));
            if (!completed)
            {
                return;
            }

            var (loaded, validation) = loadedResult;
            this.ApplyProject(loaded, markProjectDirty: false);
            this.ProjectFilePath = path;
            this.history.SetCurrentProjectFilePath(path);
            var msg = validation.Warnings.Count > 0
                ? $"Loaded with {validation.Warnings.Count} warning(s)."
                : $"Loaded {path}";
            this.StatusText = msg;
            if (validation.Warnings.Count > 0)
            {
                await this.ui.ShowValidationAsync("Load project — warnings", validation);
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanSaveClasses))]
    private async Task SaveClassesAsync()
    {
        if (!this.CanSaveClasses() || this.dialogs is null)
        {
            return;
        }

        await this.RunFileOperationAsync("Could not export classes", "Export classes failed", "Export classes cancelled", async () =>
        {
            this.Project.Classes = this.Classes.ToList();
            var baseName = FileFormat.SuggestedBaseName(this.ClassesFilePath, "untitled", FileFormat.ClassesExtension);
            var path = await this.dialogs.SaveClassesPathAsync(baseName);
            if (path is null)
            {
                return;
            }

            var snapshot = this.Classes
                .Select(c => new LabelClass { Id = c.Id, Name = c.Name, ColorArgb = c.ColorArgb })
                .ToList();
            var (completed, _) = await this.RunBusyAsync(
                "Exporting classes...",
                cancellable: false,
                (_, ct) => Task.Run(() => ClassStore.Save(this.fileSystem, snapshot, path, ct), ct));
            if (!completed)
            {
                return;
            }

            this.ClassesFilePath = path;
            this.StatusText = $"Exported classes to {path}";
        });
    }

    [RelayCommand(CanExecute = nameof(CanLoadClasses))]
    private async Task LoadClassesAsync()
    {
        if (!this.CanLoadClasses() || this.dialogs is null || this.ui is null)
        {
            return;
        }

        var previousStatus = this.StatusText;
        await this.RunFileOperationAsync("Could not import classes", "Import classes failed", "Import classes cancelled", async () =>
        {
            var path = await this.dialogs.LoadClassesPathAsync();
            if (path is null)
            {
                return;
            }

            var (completed, loadedResult) = await this.RunBusyAsync(
                "Importing classes...",
                cancellable: true,
                (_, ct) => Task.Run(() => ClassStore.Load(this.fileSystem, path, ct), ct));
            if (!completed)
            {
                return;
            }

            var (file, validation) = loadedResult;
            if (!this.CanLoadClasses())
            {
                return;
            }

            var choice = await this.ui.ConfirmClassImportAsync(
                "Import classes",
                "How would you like to apply the imported classes? Replace removes existing classes; Merge updates matching IDs and adds new ones.");
            if (choice == ClassImportChoice.Cancel)
            {
                this.StatusText = previousStatus;
                return;
            }

            if (!this.CanLoadClasses())
            {
                this.StatusText = previousStatus;
                return;
            }

            if (choice == ClassImportChoice.Replace)
            {
                this.Edit(() => this.ReplaceClasses(file.Classes));
            }
            else
            {
                this.Edit(() => this.MergeClasses(file.Classes));
            }

            this.ClassesFilePath = path;
            this.StatusText = $"Imported classes from {path}";
            if (validation.Warnings.Count > 0)
            {
                await this.ui.ShowValidationAsync("Import classes — warnings", validation);
            }
        });
    }

    public void ApplyEditedClasses(IReadOnlyList<LabelClass> classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        if (classes.Count == 0)
        {
            throw new ArgumentException("Class list must not be empty.", nameof(classes));
        }

        this.Edit(() => this.ReplaceClasses(classes));
    }

    internal IReadOnlySet<int> AnnotationClassIds()
        => this.Project.Images.SelectMany(i => i.Annotations).Select(a => a.ClassId).ToHashSet();

    [RelayCommand(CanExecute = nameof(CanExportYolo))]
    private async Task ExportYoloAsync()
    {
        if (!this.CanExportYolo() || this.dialogs is null || this.ui is null)
        {
            return;
        }

        var previousStatus = this.StatusText;
        await this.RunFileOperationAsync("Could not export YOLO dataset", "YOLO export failed", "YOLO export cancelled", async () =>
        {
            this.Project.Classes = this.Classes.ToList();
            var checkSnapshot = ProjectStore.Clone(this.Project);
            var (checkCompleted, missing) = await this.RunBusyAsync(
                "Checking images...",
                cancellable: true,
                (progress, ct) => Task.Run(() => YoloExporter.FindMissingImages(this.fileSystem, checkSnapshot, progress, ct), ct));
            if (!checkCompleted || missing is null)
            {
                return;
            }

            var skipMissing = false;
            if (missing.Count > 0)
            {
                var missingItems = missing
                    .Select(i => string.IsNullOrWhiteSpace(i.AbsolutePath) ? "(empty path)" : i.AbsolutePath)
                    .ToList();
                var proceed = await this.ui.ConfirmWithListAsync(
                    "Missing images — YOLO export",
                    $"{missing.Count} of {this.Project.Images.Count} image(s) are missing on disk and cannot be exported. Continue exporting without them, or cancel?",
                    missingItems,
                    confirmLabel: "Continue without missing",
                    cancelLabel: "Cancel export",
                    DialogIcon.Warning,
                    isDefaultConfirm: true);
                if (!proceed)
                {
                    this.StatusText = $"YOLO export cancelled ({missing.Count} missing)";
                    return;
                }

                skipMissing = true;
            }

            var folder = await this.dialogs.PickExportFolderAsync();
            if (folder is null)
            {
                this.StatusText = previousStatus;
                return;
            }

            this.Project.Classes = this.Classes.ToList();
            var exportSnapshot = ProjectStore.Clone(this.Project);
            var (exportCompleted, _) = await this.RunBusyAsync(
                "Exporting YOLO dataset...",
                cancellable: true,
                (progress, ct) => Task.Run(
                    () => YoloExporter.Export(this.fileSystem, exportSnapshot, folder, skipMissingImages: skipMissing, progress, ct),
                    ct));
            if (!exportCompleted)
            {
                return;
            }

            this.StatusText = skipMissing
                ? $"Exported YOLO dataset to {folder} (skipped {missing.Count} missing)"
                : $"Exported YOLO dataset to {folder}";
        });
    }

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private async Task ImportYoloAsync()
    {
        if (!this.CanLeaveImage() || this.dialogs is null || this.ui is null)
        {
            return;
        }

        if (!await this.ConfirmDiscardOrSaveAsync("Import YOLO dataset"))
        {
            return;
        }

        await this.RunFileOperationAsync("Could not import YOLO dataset", "YOLO import failed", "YOLO import cancelled", async () =>
        {
            var yaml = await this.dialogs.PickDataYamlAsync();
            if (yaml is null)
            {
                return;
            }

            var (completed, importResult) = await this.RunBusyAsync(
                "Importing YOLO dataset...",
                cancellable: true,
                (progress, ct) => Task.Run(() => YoloImporter.ImportFromDataYaml(this.fileSystem, yaml, progress, ct), ct));
            if (!completed)
            {
                return;
            }

            var (imported, validation) = importResult;
            var pathBefore = this.ProjectFilePath;
            if (this.Edit(() => this.CopyProject(imported)))
            {
                this.history.TagImportReplacingProjectFile(pathBefore);
                this.ProjectFilePath = null;
            }

            this.StatusText = validation.Warnings.Count > 0
                ? $"Imported {this.Project.Images.Count} images with {validation.Warnings.Count} warning(s)."
                : $"Imported {this.Project.Images.Count} images from {yaml}";
            if (validation.Warnings.Count > 0)
            {
                await this.ui.ShowValidationAsync("Import YOLO — warnings", validation);
            }
        });
    }

    private async Task<(bool Completed, bool Unused)> RunBusyAsync(
        string initialStatus,
        bool cancellable,
        Func<IProgress<OperationProgress>, CancellationToken, Task> operation)
    {
        return await this.RunBusyAsync(
            initialStatus,
            cancellable,
            async (progress, ct) =>
            {
                await operation(progress, ct);
                return true;
            });
    }

    private async Task<(bool Completed, T? Result)> RunBusyAsync<T>(
        string initialStatus,
        bool cancellable,
        Func<IProgress<OperationProgress>, CancellationToken, Task<T>> operation)
    {
        if (this.IsBusy)
        {
            return (false, default);
        }

        using var cts = new CancellationTokenSource();
        this.busyCts = cts;
        this.closeAfterFileOperation = false;
        this.IsBusy = true;
        this.IsBusyIndeterminate = true;
        this.BusyProgress = 0;
        this.CanCancelBusyOperation = cancellable;
        this.StatusText = initialStatus;

        var finished = 0;
        var rawProgress = new Progress<OperationProgress>(p =>
        {
            if (Volatile.Read(ref finished) != 0)
            {
                return;
            }

            if (p.Total > 0)
            {
                this.IsBusyIndeterminate = false;
                this.BusyProgress = p.Percentage;
            }
            else
            {
                this.IsBusyIndeterminate = true;
            }

            if (!cts.IsCancellationRequested && !string.IsNullOrWhiteSpace(p.Message))
            {
                this.StatusText = p.Message;
            }
        });
        var progress = new ThrottledProgress(rawProgress);

        var cancelled = false;
        try
        {
            var result = await operation(progress, cts.Token);
            return (true, result);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            throw;
        }
        finally
        {
            Volatile.Write(ref finished, 1);
            this.busyCts = null;
            this.CanCancelBusyOperation = false;
            this.IsBusyIndeterminate = false;
            this.BusyProgress = 0;
            if (!cancelled)
            {
                this.closeAfterFileOperation = false;
            }

            this.IsBusy = false;
        }
    }

    private async Task RunFileOperationAsync(
        string errorTitle,
        string failureStatus,
        string cancelledStatus,
        Func<Task> operation)
    {
        var shouldClose = false;
        try
        {
            await operation();
        }
        catch (OperationCanceledException)
        {
            this.StatusText = cancelledStatus;
            shouldClose = this.closeAfterFileOperation;
        }
        catch (ProjectValidationException ex)
        {
            await this.ReportFileOperationFailureAsync(errorTitle, failureStatus, ex.Result);
        }
        catch (Exception ex) when (IsHandledFileException(ex))
        {
            var vr = new ValidationResult();
            vr.AddError(ex.Message);
            await this.ReportFileOperationFailureAsync(errorTitle, failureStatus, vr);
        }
        finally
        {
            this.closeAfterFileOperation = false;
        }

        if (shouldClose)
        {
            this.CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private static bool IsHandledFileException(Exception ex) =>
        ex is IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException
            or InvalidDataException
            or FormatException
            or SecurityException;

    private async Task ReportFileOperationFailureAsync(string errorTitle, string failureStatus, ValidationResult result)
    {
        this.StatusText = failureStatus;
        if (this.ui is not null)
        {
            await this.ui.ShowValidationAsync(errorTitle, result);
        }
    }

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private void AddClass()
    {
        this.Edit(this.AddClassCore);
    }

    private void AddClassCore()
    {
        var nextId = this.Classes.Count == 0 ? 0 : this.Classes.Max(c => c.Id) + 1;
        var cls = new LabelClass { Id = nextId, Name = $"class{nextId}", ColorArgb = ClassColors.ForId(nextId) };
        this.Classes.Add(cls);
        this.Project.Classes = this.Classes.ToList();
        this.SelectedClassId = cls.Id;
        this.SelectedClassItem = cls;
        this.SaveClassesCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanStepImage))]
    private void PreviousImage()
    {
        if (this.ImageRows.Count == 0)
        {
            return;
        }

        var idx = this.SelectedRow is null ? 0 : this.ImageRows.IndexOf(this.SelectedRow);
        this.SelectedRow = this.ImageRows[(idx - 1 + this.ImageRows.Count) % this.ImageRows.Count];
    }

    [RelayCommand(CanExecute = nameof(CanStepImage))]
    private void NextImage()
    {
        if (this.ImageRows.Count == 0)
        {
            return;
        }

        var idx = this.SelectedRow is null ? 0 : this.ImageRows.IndexOf(this.SelectedRow);
        this.SelectedRow = this.ImageRows[(idx + 1) % this.ImageRows.Count];
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedAnnotation))]
    private async Task DeleteSelectedAnnotationAsync()
    {
        if (!this.CanLeaveImage())
        {
            return;
        }

        if (this.ui is null || this.SelectedRow is null || this.SelectedAnnotation is null)
        {
            return;
        }

        var row = this.SelectedRow;
        var annotation = this.SelectedAnnotation;
        var ok = await this.ui.ConfirmAsync(
            "Delete annotation",
            "Remove this annotation from the current image?");
        if (!ok)
        {
            return;
        }

        if (!this.CanLeaveImage())
        {
            return;
        }

        if (this.ImageRows.IndexOf(row) < 0 || !row.Item.Annotations.Contains(annotation))
        {
            return;
        }

        this.Edit(() =>
        {
            row.Item.Annotations.Remove(annotation);
            this.SelectedAnnotation = null;
            this.RefreshCurrentAnnotations();
        });
    }

    public void CommitAnnotation(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);

        if (this.SelectedRow is null)
        {
            return;
        }

        this.Edit(() =>
        {
            annotation.ClassId = this.SelectedClassId;
            this.SelectedRow.Item.Annotations.Add(annotation);
            this.RefreshCurrentAnnotations();
        });
    }

    public void SelectAnnotation(Annotation? annotation) => this.SelectedAnnotation = annotation;

    public void ChangeAnnotationClass(Annotation annotation, int classId)
    {
        ArgumentNullException.ThrowIfNull(annotation);

        if (this.SelectedRow is null || !this.SelectedRow.Item.Annotations.Contains(annotation))
        {
            return;
        }

        if (!this.Classes.Any(c => c.Id == classId))
        {
            return;
        }

        if (annotation.ClassId == classId)
        {
            this.SelectedClassId = classId;
            this.SelectedClassItem = this.Classes.FirstOrDefault(c => c.Id == classId);
            this.SelectedAnnotation = annotation;
            return;
        }

        this.Edit(() =>
        {
            annotation.ClassId = classId;
            this.SelectedClassId = classId;
            this.SelectedClassItem = this.Classes.FirstOrDefault(c => c.Id == classId);
            this.SelectedAnnotation = annotation;
        });
    }

    private void ApplyProject(AnnotationProject loaded, bool markProjectDirty)
    {
        this.CancelAnnotationEdit();
        this.history.IsSuppressed = true;
        try
        {
            this.CopyProject(loaded);
        }
        finally
        {
            this.history.IsSuppressed = false;
        }

        this.history.Reset(this.Project, projectClean: !markProjectDirty);
        this.OnHistoryChanged();
    }

    private void CopyProject(AnnotationProject loaded)
    {
        this.CancelAnnotationEdit();
        this.Project.Classes.Clear();
        this.Project.Classes.AddRange(loaded.Classes);
        this.Project.Images.Clear();
        this.Project.Images.AddRange(loaded.Images);
        this.SyncCollections();
    }

    private void MergeClasses(IEnumerable<LabelClass> incoming)
    {
        var merged = this.Classes.ToDictionary(c => c.Id);
        foreach (var c in incoming)
        {
            merged[c.Id] = c;
        }

        this.ReplaceClasses(merged.Values);
    }

    private void ReplaceClasses(IEnumerable<LabelClass> incoming)
    {
        var selectedId = this.SelectedClassId;
        this.Classes.Clear();
        foreach (var source in incoming.OrderBy(c => c.Id))
        {
            this.Classes.Add(new LabelClass
            {
                Id = source.Id,
                Name = source.Name,
                ColorArgb = source.ColorArgb,
            });
        }

        this.Project.Classes = this.Classes.ToList();
        this.EnsureDefaultClass();
        this.SelectedClassItem = this.Classes.FirstOrDefault(c => c.Id == selectedId)
            ?? this.Classes.FirstOrDefault();
        this.SaveClassesCommand.NotifyCanExecuteChanged();
    }

    internal void AddImages(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var existing = this.Project.Images
            .Select(i => i.AbsolutePath)
            .ToHashSet(PathComparer);
        var toAdd = new List<string>();
        foreach (var path in paths)
        {
            if (existing.Add(path))
            {
                toAdd.Add(path);
            }
        }

        if (toAdd.Count == 0)
        {
            this.StatusText = "No new images";
            return;
        }

        var addedRows = new List<ImageRowViewModel>(toAdd.Count);
        this.Edit(() =>
        {
            this.EnsureDefaultClass();
            foreach (var path in toAdd)
            {
                var item = new ImageItem { AbsolutePath = path };
                this.Project.Images.Add(item);
                var row = new ImageRowViewModel(item);
                this.ImageRows.Add(row);
                addedRows.Add(row);
            }

            if (this.SelectedRow is null && this.ImageRows.Count > 0)
            {
                this.SelectedRow = this.ImageRows[0];
            }
        });

        this.StartCheckMissingRows(addedRows, cancelPrevious: false);

        this.NotifyImageCountCommands();
        if (this.imageLoadError is not null)
        {
            this.UpdateStatus();
            return;
        }

        var idx = this.SelectedRow is null ? 0 : this.ImageRows.IndexOf(this.SelectedRow) + 1;
        var noun = toAdd.Count == 1 ? "image" : "images";
        this.StatusText = $"{idx} / {this.ImageRows.Count} — Added {toAdd.Count} {noun}";
    }

    private void SyncCollections(bool ensureDefaultClass = true)
    {
        this.SyncClasses(ensureDefaultClass);
        this.SyncImages();
    }

    private void SyncClasses(bool ensureDefaultClass)
    {
        this.Classes.Clear();
        foreach (var c in this.Project.Classes.OrderBy(c => c.Id))
        {
            this.Classes.Add(c);
        }

        if (ensureDefaultClass)
        {
            this.EnsureDefaultClass();
        }

        var selectedClass = this.Classes.FirstOrDefault(c => c.Id == this.SelectedClassId)
                            ?? this.Classes.FirstOrDefault();
        this.SelectedClassItem = selectedClass;
        if (selectedClass is null)
        {
            this.SelectedClassId = 0;
        }

        this.SaveClassesCommand.NotifyCanExecuteChanged();
    }

    private void SyncImages(Func<IReadOnlyList<ImageRowViewModel>, ImageRowViewModel?>? selectRow = null)
    {
        this.ImageRows.Clear();
        foreach (var img in this.Project.Images)
        {
            this.ImageRows.Add(new ImageRowViewModel(img));
        }

        this.SelectedRow = selectRow?.Invoke(this.ImageRows)
            ?? (this.ImageRows.Count > 0 ? this.ImageRows[0] : null);
        this.StartCheckMissingRows(this.ImageRows.ToList(), cancelPrevious: true);
        this.UpdateStatus();
        this.NotifyImageCountCommands();
    }

    private void StartLoadCurrentImage()
    {
        if (this.disposed)
        {
            return;
        }

        var path = this.SelectedRow?.Item.AbsolutePath;
        if (this.CurrentBitmap is not null
            && path is not null
            && string.Equals(path, this.loadedBitmapPath, PathComparison))
        {
            this.imageLoadError = null;
            this.UpdateStatus();
            return;
        }

        if (this.IsLoadingImage
            && path is not null
            && string.Equals(path, this.loadingBitmapPath, PathComparison))
        {
            this.UpdateStatus();
            return;
        }

        this.CancelPendingImageLoad();
        this.ClearCurrentBitmap();
        if (path is null)
        {
            this.UpdateStatus();
            return;
        }

        var version = ++this.imageLoadVersion;
        var cts = new CancellationTokenSource();
        lock (this.imageLoadGate)
        {
            this.imageLoadCts = cts;
        }

        this.loadingBitmapPath = path;
        this.IsLoadingImage = true;
        this.UpdateStatus();
        this.currentImageLoadTask = this.LoadCurrentImageCoreAsync(path, version, cts);
    }

    private async Task LoadCurrentImageCoreAsync(
        string path,
        long version,
        CancellationTokenSource cts)
    {
        var fs = this.fileSystem;
        var fileName = fs.Path.GetFileName(path);
        var decodeBitmap = this.DecodeBitmap;
        ImageLoadOutcome? outcome = null;
        try
        {
            try
            {
                var token = cts.Token;
                outcome = await Task.Run(
                    () => TryLoadBitmap(fs, path, fileName, decodeBitmap, token),
                    token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                outcome = new ImageLoadOutcome(null, $"Warning: could not load \"{fileName}\" ({ex.Message})");
            }
        }
        finally
        {
            this.FinishImageLoadCts(cts);

            if (!this.disposed && version == this.imageLoadVersion)
            {
                this.IsLoadingImage = false;
                this.loadingBitmapPath = null;
            }
        }

        if (this.disposed || version != this.imageLoadVersion)
        {
            outcome?.Bitmap?.Dispose();
            return;
        }

        if (outcome is null)
        {
            return;
        }

        if (outcome.Bitmap is not null)
        {
            var previous = this.CurrentBitmap;
            this.CurrentBitmap = outcome.Bitmap;
            this.loadedBitmapPath = path;
            this.HasCurrentImage = true;
            if (previous is not null && !ReferenceEquals(previous, outcome.Bitmap))
            {
                previous.Dispose();
            }

            if (this.SelectedRow is not null && string.Equals(this.SelectedRow.Item.AbsolutePath, path, PathComparison))
            {
                this.SelectedRow.SetMissing(false);
            }

            if (this.loadingStatusText is not null
                && string.Equals(this.StatusText, this.loadingStatusText, StringComparison.Ordinal))
            {
                this.UpdateStatus();
            }
        }
        else
        {
            if (outcome.FileMissing
                && this.SelectedRow is not null
                && string.Equals(this.SelectedRow.Item.AbsolutePath, path, PathComparison))
            {
                this.SelectedRow.SetMissing(true);
            }

            this.imageLoadError = outcome.ErrorMessage;
            this.UpdateStatus();
        }
    }

    private static ImageLoadOutcome TryLoadBitmap(
        IFileSystem fs,
        string path,
        string fileName,
        Func<Stream, Bitmap> decodeBitmap,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!fs.File.Exists(path))
        {
            return new ImageLoadOutcome(null, $"Warning: image file not found ({fileName})", FileMissing: true);
        }

        try
        {
            using var stream = fs.File.OpenRead(path);
            if (stream.CanSeek && stream.Length == 0)
            {
                throw new InvalidDataException("Image file is empty.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            var bitmap = decodeBitmap(stream);
            if (cancellationToken.IsCancellationRequested)
            {
                bitmap.Dispose();
                return new ImageLoadOutcome(null, null);
            }

            return new ImageLoadOutcome(bitmap, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (IsHandledFileException(ex))
        {
            return new ImageLoadOutcome(null, $"Warning: could not load \"{fileName}\" ({ex.Message})");
        }
    }

    private void FinishImageLoadCts(CancellationTokenSource cts)
    {
        var disposeNow = false;
        lock (this.imageLoadGate)
        {
            if (ReferenceEquals(this.imageLoadCts, cts))
            {
                this.imageLoadCts = null;
            }

            if (ReferenceEquals(this.imageLoadCtsCanceling, cts))
            {
                this.imageLoadCtsDisposeAfterCancel = cts;
            }
            else
            {
                disposeNow = true;
            }
        }

        if (disposeNow)
        {
            cts.Dispose();
        }
    }

    private void CancelPendingImageLoad()
    {
        this.imageLoadVersion++;
        this.loadingBitmapPath = null;
        this.IsLoadingImage = false;

        CancellationTokenSource? cts;
        lock (this.imageLoadGate)
        {
            cts = this.imageLoadCts;
            this.imageLoadCts = null;
            if (cts is not null)
            {
                this.imageLoadCtsCanceling = cts;
            }
        }

        if (cts is null)
        {
            return;
        }

        // Completion may run inline and take the lock. Dispose waits until Cancel returns.
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The load completion disposed the source after it won the lock.
        }
        finally
        {
            CancellationTokenSource? deferred;
            lock (this.imageLoadGate)
            {
                if (ReferenceEquals(this.imageLoadCtsCanceling, cts))
                {
                    this.imageLoadCtsCanceling = null;
                }

                deferred = this.imageLoadCtsDisposeAfterCancel;
                this.imageLoadCtsDisposeAfterCancel = null;
            }

            deferred?.Dispose();
        }
    }

    private void ClearCurrentBitmap()
    {
        var previous = this.CurrentBitmap;
        this.CurrentBitmap = null;
        this.loadedBitmapPath = null;
        this.HasCurrentImage = false;
        this.imageLoadError = null;
        previous?.Dispose();
    }

    private void RefreshCurrentAnnotations()
    {
        this.CurrentAnnotations.Clear();
        if (this.SelectedRow is null)
        {
            return;
        }

        foreach (var a in this.SelectedRow.Item.Annotations)
        {
            this.CurrentAnnotations.Add(a);
        }

        this.SelectedRow.Refresh();
    }

    private void UpdateStatus()
    {
        if (this.ImageRows.Count == 0)
        {
            this.imageLoadError = null;
            this.loadingStatusText = null;
            this.StatusText = "No images loaded";
            return;
        }

        var idx = this.SelectedRow is null ? 0 : this.ImageRows.IndexOf(this.SelectedRow) + 1;
        if (this.IsLoadingImage && this.loadingBitmapPath is not null)
        {
            var loadingName = this.fileSystem.Path.GetFileName(this.loadingBitmapPath);
            this.StatusText = $"{idx} / {this.ImageRows.Count} — Loading {loadingName}...";
            this.loadingStatusText = this.StatusText;
            return;
        }

        this.loadingStatusText = null;
        this.StatusText = this.imageLoadError is null
            ? $"{idx} / {this.ImageRows.Count}"
            : $"{idx} / {this.ImageRows.Count} — {this.imageLoadError}";
    }

    private void EnsureDefaultClass()
    {
        if (this.restoring)
        {
            return;
        }

        if (this.Classes.Count == 0)
        {
            this.AddClass();
        }

        if (!this.Classes.Any(c => c.Id == this.SelectedClassId))
        {
            this.SelectedClassId = this.Classes[0].Id;
        }
    }

    private Task StartCheckMissingRows(IReadOnlyList<ImageRowViewModel> rows, bool cancelPrevious)
    {
        if (cancelPrevious)
        {
            this.CancelMissingCheck();
        }

        if (this.disposed || rows.Count == 0)
        {
            return Task.CompletedTask;
        }

        this.missingCheckCts ??= new CancellationTokenSource();
        var ct = this.missingCheckCts.Token;
        var fs = this.fileSystem;
        var checkTask = this.CheckMissingRowsCoreAsync(fs, rows, ct);
        this.missingCheckTask = this.missingCheckTask.IsCompleted
            ? checkTask
            : Task.WhenAll(this.missingCheckTask, checkTask);
        return checkTask;
    }

    private async Task CheckMissingRowsCoreAsync(
        IFileSystem fs,
        IReadOnlyList<ImageRowViewModel> rows,
        CancellationToken cancellationToken)
    {
        var snapshots = new (ImageRowViewModel Row, string Path)[rows.Count];
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            snapshots[i] = (row, row.Item.AbsolutePath);
        }

        List<(ImageRowViewModel Row, bool Missing)> results;
        try
        {
            results = await Task.Run(
                () =>
                {
                    var list = new List<(ImageRowViewModel Row, bool Missing)>(snapshots.Length);
                    foreach (var (row, path) in snapshots)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        list.Add((row, !fs.File.Exists(path)));
                    }

                    return list;
                },
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (this.disposed || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        foreach (var (row, isMissing) in results)
        {
            row.SetMissing(isMissing);
        }
    }

    private void CancelMissingCheck()
    {
        var cts = this.missingCheckCts;
        this.missingCheckCts = null;
        cts?.Cancel();
        cts?.Dispose();
    }

    private sealed record ImageLoadOutcome(Bitmap? Bitmap, string? ErrorMessage, bool FileMissing = false);

    private sealed record PendingImageEdit(int ImageIndex, ImageItem Image, ImageSnapshot BeforeSnapshot);
}
