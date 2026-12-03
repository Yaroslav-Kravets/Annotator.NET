// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.ViewModels;

using System.Collections.ObjectModel;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private const string ImageSwitchBlockedMessage =
        "Finish the polygon with Enter, or cancel it with Esc, before switching images.";

    private readonly ProjectHistory history;
    private IFileDialogService? dialogs;
    private IUserInteractionService? ui;
    private string? loadedBitmapPath;
    private string? imageLoadError;
    private AnnotationProject? pendingBeforeEdit;
    private bool restoring;
    private bool disposed;
    private ImageRowViewModel? selectedRow;

    public AnnotationProject Project { get; } = new();

    public MainViewModel()
    {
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
    private bool classesDirty;
    [ObservableProperty]
    private bool hasCurrentImage;

    public void AttachServices(IFileDialogService dialogs, IUserInteractionService ui)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(ui);
        this.dialogs = dialogs;
        this.ui = ui;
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

        if (disposing)
        {
            this.ClearCurrentBitmap();
        }

        this.disposed = true;
    }

    private void HandleSelectedRowChanged()
    {
        this.SelectedAnnotation = null;
        this.LoadCurrentImage();
        this.RefreshCurrentAnnotations();
        this.UpdateStatus();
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
    }

    private bool CanLeaveImage() => this.AllowImageSwitch?.Invoke() != false;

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

    partial void OnIsDirtyChanged(bool value) =>
        this.SaveProjectCommand.NotifyCanExecuteChanged();

    partial void OnClassesDirtyChanged(bool value) =>
        this.SaveClassesCommand.NotifyCanExecuteChanged();

    public void MarkProjectClean()
    {
        this.history.MarkProjectClean();
        this.OnHistoryChanged();
    }

    public void MarkClassesClean()
    {
        this.history.MarkClassesClean();
        this.OnHistoryChanged();
    }

    public void BeginAnnotationEdit()
    {
        this.Project.Classes = this.Classes.ToList();
        this.pendingBeforeEdit = ProjectStore.Clone(this.Project);
    }

    public void CommitAnnotationEdit()
    {
        if (this.pendingBeforeEdit is null)
        {
            return;
        }

        this.Project.Classes = this.Classes.ToList();
        this.history.CommitBeforeAndAfter(this.pendingBeforeEdit, this.Project);
        this.pendingBeforeEdit = null;
        this.OnHistoryChanged();
    }

    public void CancelAnnotationEdit() => this.pendingBeforeEdit = null;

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
        this.ClassesDirty = this.history.AreClassesDirty;
        this.UndoCommand.NotifyCanExecuteChanged();
        this.RedoCommand.NotifyCanExecuteChanged();
        this.SaveClassesCommand.NotifyCanExecuteChanged();
        this.LoadClassesCommand.NotifyCanExecuteChanged();
    }

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private void RestoreSnapshot(AnnotationProject snapshot)
    {
        var previousPaths = this.Project.Images
            .Select(i => i.AbsolutePath)
            .ToHashSet(PathComparer);
        var path = this.SelectedRow?.Item.AbsolutePath;
        var annId = this.SelectedAnnotation?.Id;
        this.restoring = true;
        this.history.IsSuppressed = true;
        try
        {
            this.Project.Classes.Clear();
            this.Project.Classes.AddRange(snapshot.Classes);
            this.Project.Images.Clear();
            this.Project.Images.AddRange(snapshot.Images);
            this.SyncClasses(ensureDefaultClass: false);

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
        finally
        {
            this.history.IsSuppressed = false;
            this.restoring = false;
        }

        this.OnHistoryChanged();
        this.NotifyImageCountCommands();
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (!this.CanLeaveImage())
        {
            return;
        }

        var restored = this.history.TryUndo();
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

        var restored = this.history.TryRedo();
        if (restored is { } step)
        {
            this.ApplyHistoryStep(step);
        }
    }

    private void ApplyHistoryStep((AnnotationProject Project, bool RestoresProjectFilePath, string? ProjectFilePath) step)
    {
        this.RestoreSnapshot(step.Project);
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
        if (this.dialogs is null)
        {
            return;
        }

        this.AddImages(ImageFileScanner.FromFiles(await this.dialogs.PickImageFilesAsync()));
    }

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private async Task OpenFolderAsync()
    {
        if (this.dialogs is null)
        {
            return;
        }

        var folder = await this.dialogs.PickFolderAsync();
        if (folder is not null)
        {
            this.AddImages(ImageFileScanner.FromFolder(folder));
        }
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

        var display = this.SelectedRow.Display;
        var ok = await this.ui.ConfirmAsync(
            "Remove image",
            $"Remove \"{display}\" from the project? The file on disk is kept; annotations on this image are removed from the project.");
        if (!ok)
        {
            return;
        }

        var row = this.SelectedRow;
        var idx = this.ImageRows.IndexOf(row);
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
    private Task SaveProjectAsync() => this.SaveProjectCoreAsync(forcePrompt: false);

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private Task SaveProjectAsAsync() => this.SaveProjectCoreAsync(forcePrompt: true);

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
        if (this.dialogs is null)
        {
            return false;
        }

        var saved = false;
        await this.RunFileOperationAsync("Could not save project", "Save project failed", async () =>
        {
            this.Project.Classes = this.Classes.ToList();
            if (!forcePrompt && !string.IsNullOrWhiteSpace(this.ProjectFilePath))
            {
                ProjectStore.Save(this.Project, this.ProjectFilePath);
                this.StatusText = $"Saved {this.ProjectFilePath}";
                this.MarkProjectClean();
                saved = true;
                return;
            }

            var baseName = FileFormat.SuggestedBaseName(this.ProjectFilePath, "untitled", FileFormat.ProjectExtension);
            var path = await this.dialogs.SaveProjectPathAsync(baseName, this.ProjectFilePath);
            if (path is null)
            {
                return;
            }

            ProjectStore.Save(this.Project, path);
            this.ProjectFilePath = path;
            this.StatusText = $"Saved {path}";
            this.MarkProjectClean();
            saved = true;
        });

        return saved;
    }

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private async Task LoadProjectAsync()
    {
        if (!this.CanLeaveImage())
        {
            return;
        }

        if (this.dialogs is null || this.ui is null)
        {
            return;
        }

        if (!await this.ConfirmDiscardOrSaveAsync("Load project"))
        {
            return;
        }

        var path = await this.dialogs.LoadProjectPathAsync(this.ProjectFilePath);
        if (path is null)
        {
            return;
        }

        await this.RunFileOperationAsync("Could not load project", "Load project failed", async () =>
        {
            var (loaded, validation) = ProjectStore.Load(path);
            this.ApplyProject(loaded, markProjectDirty: false);
            this.ProjectFilePath = path;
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
        if (this.dialogs is null)
        {
            return;
        }

        await this.RunFileOperationAsync("Could not export classes", "Export classes failed", async () =>
        {
            this.Project.Classes = this.Classes.ToList();
            var baseName = FileFormat.SuggestedBaseName(this.ClassesFilePath, "untitled", FileFormat.ClassesExtension);
            var path = await this.dialogs.SaveClassesPathAsync(baseName);
            if (path is null)
            {
                return;
            }

            ClassStore.Save(this.Classes, path);
            this.ClassesFilePath = path;
            this.StatusText = $"Exported classes to {path}";
            this.MarkClassesClean();
        });
    }

    [RelayCommand(CanExecute = nameof(CanLoadClasses))]
    private async Task LoadClassesAsync()
    {
        if (!this.CanLoadClasses())
        {
            return;
        }

        if (this.dialogs is null || this.ui is null)
        {
            return;
        }

        var path = await this.dialogs.LoadClassesPathAsync();
        if (path is null)
        {
            return;
        }

        await this.RunFileOperationAsync("Could not import classes", "Import classes failed", async () =>
        {
            var (file, validation) = ClassStore.Load(path);
            var choice = await this.ui.ConfirmClassImportAsync(
                "Import classes",
                "How would you like to apply the imported classes? Replace removes existing classes; Merge updates matching IDs and adds new ones.");
            if (choice == ClassImportChoice.Cancel)
            {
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
            this.MarkClassesClean();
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
        if (this.dialogs is null || this.ui is null)
        {
            return;
        }

        var missing = YoloExporter.FindMissingImages(this.Project);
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
                cancelLabel: "Cancel export");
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
            return;
        }

        await this.RunFileOperationAsync("Could not export YOLO dataset", "YOLO export failed", () =>
        {
            this.Project.Classes = this.Classes.ToList();
            YoloExporter.Export(this.Project, folder, skipMissingImages: skipMissing);
            this.StatusText = skipMissing
                ? $"Exported YOLO dataset to {folder} (skipped {missing.Count} missing)"
                : $"Exported YOLO dataset to {folder}";
            return Task.CompletedTask;
        });
    }

    [RelayCommand(CanExecute = nameof(CanLeaveImage))]
    private async Task ImportYoloAsync()
    {
        if (!this.CanLeaveImage())
        {
            return;
        }

        if (this.dialogs is null || this.ui is null)
        {
            return;
        }

        var yaml = await this.dialogs.PickDataYamlAsync();
        if (yaml is null)
        {
            return;
        }

        await this.RunFileOperationAsync("Could not import YOLO dataset", "YOLO import failed", async () =>
        {
            var (imported, validation) = YoloImporter.ImportFromDataYaml(yaml);
            var pathBefore = this.ProjectFilePath;
            if (this.Edit(() => this.CopyProject(imported)))
            {
                this.ProjectFilePath = null;
                this.history.TagImportReplacingProjectFile(pathBefore);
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

    private async Task RunFileOperationAsync(string errorTitle, string failureStatus, Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (ProjectValidationException ex)
        {
            await this.ReportFileOperationFailureAsync(errorTitle, failureStatus, ex.Result);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            var vr = new ValidationResult();
            vr.AddError(ex.Message);
            await this.ReportFileOperationFailureAsync(errorTitle, failureStatus, vr);
        }
    }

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
        if (this.ui is null || this.SelectedRow is null || this.SelectedAnnotation is null)
        {
            return;
        }

        var ok = await this.ui.ConfirmAsync(
            "Delete annotation",
            "Remove this annotation from the current image?");
        if (!ok)
        {
            return;
        }

        var row = this.SelectedRow;
        var annotation = this.SelectedAnnotation;
        this.Edit(() =>
        {
            row.Item.Annotations.Remove(annotation);
            this.SelectedAnnotation = null;
            this.RefreshCurrentAnnotations();
        });
    }

    public void CommitAnnotation(Annotation annotation)
    {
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
        if (this.SelectedRow is null)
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
        this.history.IsSuppressed = true;
        try
        {
            this.CopyProject(loaded);
        }
        finally
        {
            this.history.IsSuppressed = false;
        }

        this.history.Reset(this.Project, projectClean: !markProjectDirty, classesClean: this.Classes.Count == 0);
        this.OnHistoryChanged();
    }

    private void CopyProject(AnnotationProject loaded)
    {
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

        this.Edit(() =>
        {
            this.EnsureDefaultClass();
            foreach (var path in toAdd)
            {
                var item = new ImageItem { AbsolutePath = path };
                this.Project.Images.Add(item);
                this.ImageRows.Add(new ImageRowViewModel(item));
            }

            if (this.SelectedRow is null && this.ImageRows.Count > 0)
            {
                this.SelectedRow = this.ImageRows[0];
            }
        });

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
        this.UpdateStatus();
        this.NotifyImageCountCommands();
    }

    private void LoadCurrentImage()
    {
        var fs = AppIo.FileSystem;
        var path = this.SelectedRow?.Item.AbsolutePath;
        if (this.CurrentBitmap is not null
            && path is not null
            && fs.File.Exists(path)
            && string.Equals(path, this.loadedBitmapPath, PathComparison))
        {
            this.imageLoadError = null;
            return;
        }

        this.ClearCurrentBitmap();
        if (path is null)
        {
            return;
        }

        var fileName = fs.Path.GetFileName(path);
        if (!fs.File.Exists(path))
        {
            this.imageLoadError = $"Warning: image file not found ({fileName})";
            return;
        }

        try
        {
            using var stream = fs.File.OpenRead(path);
            if (stream.CanSeek && stream.Length == 0)
            {
                throw new InvalidDataException("Image file is empty.");
            }

            this.CurrentBitmap = this.DecodeBitmap(stream);
            this.loadedBitmapPath = path;
            this.HasCurrentImage = true;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException)
        {
            this.ClearCurrentBitmap();
            this.imageLoadError = $"Warning: could not load \"{fileName}\" ({ex.Message})";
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
            this.StatusText = "No images loaded";
            return;
        }

        var idx = this.SelectedRow is null ? 0 : this.ImageRows.IndexOf(this.SelectedRow) + 1;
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
}
