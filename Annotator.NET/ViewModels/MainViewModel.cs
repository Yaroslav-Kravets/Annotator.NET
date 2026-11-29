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

public partial class MainViewModel : ObservableObject
{
    private IFileDialogService? dialogs;
    private IUserInteractionService? ui;
    private string? loadedBitmapPath;

    public AnnotationProject Project { get; } = new();

    public ObservableCollection<ImageRowViewModel> ImageRows { get; } = new();

    public ObservableCollection<LabelClass> Classes { get; } = new();

    public ObservableCollection<Annotation> CurrentAnnotations { get; } = new();

    [ObservableProperty]
    private ImageRowViewModel? selectedRow;
    [ObservableProperty]
    private Bitmap? currentBitmap;
    [ObservableProperty]
    private int selectedClassId;
    [ObservableProperty]
    private LabelClass? selectedClassItem;
    [ObservableProperty]
    private string editClassName = string.Empty;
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
        this.dialogs = dialogs;
        this.ui = ui;
    }

    partial void OnSelectedRowChanged(ImageRowViewModel? value)
    {
        this.SelectedAnnotation = null;
        this.LoadCurrentImage();
        this.RefreshCurrentAnnotations();
        this.UpdateStatus();
        this.RemoveSelectedImageCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedClassItemChanged(LabelClass? value)
    {
        this.EditClassName = value?.Name ?? string.Empty;
        if (value is not null)
        {
            this.SelectedClassId = value.Id;
        }

        this.DeleteSelectedClassCommand.NotifyCanExecuteChanged();
        this.ApplyClassRenameCommand.NotifyCanExecuteChanged();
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

    partial void OnEditClassNameChanged(string value) =>
        this.ApplyClassRenameCommand.NotifyCanExecuteChanged();

    partial void OnIsDirtyChanged(bool value) =>
        this.SaveProjectCommand.NotifyCanExecuteChanged();

    partial void OnClassesDirtyChanged(bool value) =>
        this.SaveClassesCommand.NotifyCanExecuteChanged();

    public void MarkProjectDirty() => this.IsDirty = true;

    public void MarkProjectClean() => this.IsDirty = false;

    public void MarkClassesDirty() => this.ClassesDirty = true;

    public void MarkClassesClean() => this.ClassesDirty = false;

    private bool CanSaveProject() => this.IsDirty;

    private bool CanExportYolo() => this.Project.Images.Count > 0;

    private bool CanSaveClasses() => this.ClassesDirty && this.Classes.Count > 0;

    private bool CanApplyClassRename() =>
        this.SelectedClassItem is not null
        && !string.IsNullOrWhiteSpace(this.EditClassName)
        && !string.Equals(this.EditClassName.Trim(), this.SelectedClassItem.Name, StringComparison.Ordinal);

    private bool CanDeleteSelectedClass() =>
        this.SelectedClassItem is not null && this.Classes.Count > 1;

    private bool CanDeleteSelectedAnnotation() => this.SelectedAnnotation is not null;

    private bool CanStepImage() => this.ImageRows.Count > 1;

    private bool CanRemoveSelectedImage() => this.SelectedRow is not null;

    private void NotifyImageCountCommands()
    {
        this.ExportYoloCommand.NotifyCanExecuteChanged();
        this.PreviousImageCommand.NotifyCanExecuteChanged();
        this.NextImageCommand.NotifyCanExecuteChanged();
        this.RemoveSelectedImageCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ShowManual() => this.ShowManualRequested?.Invoke(this, EventArgs.Empty);

    public event EventHandler? ShowManualRequested;

    [RelayCommand]
    private async Task OpenFilesAsync()
    {
        if (this.dialogs is null)
        {
            return;
        }

        this.AddImages(ImageFileScanner.FromFiles(await this.dialogs.PickImageFilesAsync()));
    }

    [RelayCommand]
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

        var idx = this.ImageRows.IndexOf(this.SelectedRow);
        var item = this.SelectedRow.Item;
        this.Project.Images.Remove(item);
        this.ImageRows.Remove(this.SelectedRow);
        this.SelectedRow = this.ImageRows.Count > 0
            ? this.ImageRows[Math.Min(idx, this.ImageRows.Count - 1)]
            : null;
        this.MarkProjectDirty();
        this.NotifyImageCountCommands();
        this.UpdateStatus();
    }

    [RelayCommand(CanExecute = nameof(CanSaveProject))]
    private async Task SaveProjectAsync()
    {
        if (this.dialogs is null)
        {
            return;
        }

        this.Project.Classes = this.Classes.ToList();
        if (!string.IsNullOrWhiteSpace(this.ProjectFilePath))
        {
            ProjectStore.Save(this.Project, this.ProjectFilePath);
            this.StatusText = $"Saved {this.ProjectFilePath}";
            this.MarkProjectClean();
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
    }

    [RelayCommand]
    private async Task LoadProjectAsync()
    {
        if (this.dialogs is null || this.ui is null)
        {
            return;
        }

        var path = await this.dialogs.LoadProjectPathAsync(this.ProjectFilePath);
        if (path is null)
        {
            return;
        }

        try
        {
            var (loaded, validation) = ProjectStore.Load(path);
            this.ApplyProject(loaded, markProjectDirty: false);
            this.ProjectFilePath = path;
            this.MarkProjectClean();
            this.MarkClassesAfterProjectLoad();
            var msg = validation.Warnings.Count > 0
                ? $"Loaded with {validation.Warnings.Count} warning(s)."
                : $"Loaded {path}";
            this.StatusText = msg;
            if (validation.Warnings.Count > 0)
            {
                await this.ui.ShowValidationAsync("Load project — warnings", validation);
            }
        }
        catch (ProjectValidationException ex)
        {
            await this.ui.ShowValidationAsync("Could not load project", ex.Result);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSaveClasses))]
    private async Task SaveClassesAsync()
    {
        if (this.dialogs is null)
        {
            return;
        }

        this.Project.Classes = this.Classes.ToList();
        var baseName = FileFormat.SuggestedBaseName(this.ClassesFilePath, "untitled", FileFormat.ClassesExtension);
        var path = await this.dialogs.SaveClassesPathAsync(baseName);
        if (path is null)
        {
            return;
        }

        ClassStore.Save(this.Classes, path);
        this.ClassesFilePath = path;
        this.StatusText = $"Saved classes to {path}";
        this.MarkClassesClean();
    }

    [RelayCommand]
    private async Task LoadClassesAsync()
    {
        if (this.dialogs is null || this.ui is null)
        {
            return;
        }

        var path = await this.dialogs.LoadClassesPathAsync();
        if (path is null)
        {
            return;
        }

        try
        {
            var (file, validation) = ClassStore.Load(path);
            var replace = await this.ui.ConfirmAsync(
                "Load classes",
                "Replace all existing classes? (Yes = replace, No = merge by id)");
            if (replace)
            {
                if (!this.CanReplaceClasses(file.Classes))
                {
                    var vr = new ValidationResult();
                    vr.AddError("Cannot replace: some annotations use class ids that are not in this file.");
                    await this.ui.ShowValidationAsync("Load classes", vr);
                    return;
                }

                this.ReplaceClasses(file.Classes);
            }
            else
            {
                this.MergeClasses(file.Classes);
            }

            this.ClassesFilePath = path;
            this.StatusText = $"Loaded classes from {path}";
            this.MarkClassesClean();
            if (validation.Warnings.Count > 0)
            {
                await this.ui.ShowValidationAsync("Load classes — warnings", validation);
            }
        }
        catch (ProjectValidationException ex)
        {
            await this.ui.ShowValidationAsync("Could not load classes", ex.Result);
        }
    }

    [RelayCommand(CanExecute = nameof(CanApplyClassRename))]
    private void ApplyClassRename()
    {
        if (this.SelectedClassItem is null || string.IsNullOrWhiteSpace(this.EditClassName))
        {
            return;
        }

        this.SelectedClassItem.Name = this.EditClassName.Trim();
        var idx = this.Classes.IndexOf(this.SelectedClassItem);
        if (idx >= 0)
        {
            this.Classes[idx] = this.SelectedClassItem;
        }

        this.Project.Classes = this.Classes.ToList();
        this.MarkProjectDirty();
        this.MarkClassesDirty();
        this.ApplyClassRenameCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedClass))]
    private async Task DeleteSelectedClassAsync()
    {
        if (this.SelectedClassItem is null || this.ui is null)
        {
            return;
        }

        var id = this.SelectedClassItem.Id;
        if (this.Project.Images.SelectMany(i => i.Annotations).Any(a => a.ClassId == id))
        {
            var vr = new ValidationResult();
            vr.AddError("Cannot delete: annotations still use this class.");
            await this.ui.ShowValidationAsync("Delete class", vr);
            return;
        }

        var ok = await this.ui.ConfirmAsync(
            "Delete class",
            $"Delete class \"{this.SelectedClassItem.Name}\"?");
        if (!ok)
        {
            return;
        }

        this.Classes.Remove(this.SelectedClassItem);
        this.Project.Classes = this.Classes.ToList();
        this.MarkProjectDirty();
        this.MarkClassesDirty();
        this.EnsureDefaultClass();
        this.DeleteSelectedClassCommand.NotifyCanExecuteChanged();
        this.SaveClassesCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanExportYolo))]
    private async Task ExportYoloAsync()
    {
        if (this.dialogs is null)
        {
            return;
        }

        var folder = await this.dialogs.PickExportFolderAsync();
        if (folder is null)
        {
            return;
        }

        this.Project.Classes = this.Classes.ToList();
        YoloExporter.Export(this.Project, folder);
        this.StatusText = $"Exported YOLO dataset to {folder}";
    }

    [RelayCommand]
    private async Task ImportYoloAsync()
    {
        if (this.dialogs is null)
        {
            return;
        }

        var yaml = await this.dialogs.PickDataYamlAsync();
        if (yaml is null)
        {
            return;
        }

        var imported = YoloImporter.ImportFromDataYaml(yaml);
        this.ApplyProject(imported, markProjectDirty: true);
        this.ProjectFilePath = null;
        this.MarkClassesAfterProjectLoad();
        this.StatusText = $"Imported {this.Project.Images.Count} images from {yaml}";
    }

    [RelayCommand]
    private void AddClass()
    {
        var nextId = this.Classes.Count == 0 ? 0 : this.Classes.Max(c => c.Id) + 1;
        var cls = new LabelClass { Id = nextId, Name = $"class{nextId}", ColorArgb = DefaultColors[nextId % DefaultColors.Length] };
        this.Classes.Add(cls);
        this.Project.Classes = this.Classes.ToList();
        this.SelectedClassId = cls.Id;
        this.SelectedClassItem = cls;
        this.MarkProjectDirty();
        this.MarkClassesDirty();
        this.DeleteSelectedClassCommand.NotifyCanExecuteChanged();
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

        this.SelectedRow.Item.Annotations.Remove(this.SelectedAnnotation);
        this.SelectedAnnotation = null;
        this.RefreshCurrentAnnotations();
        this.MarkProjectDirty();
    }

    public void CommitAnnotation(Annotation annotation)
    {
        if (this.SelectedRow is null)
        {
            return;
        }

        annotation.ClassId = this.SelectedClassId;
        this.SelectedRow.Item.Annotations.Add(annotation);
        this.RefreshCurrentAnnotations();
        this.MarkProjectDirty();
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

        annotation.ClassId = classId;
        this.SelectedClassId = classId;
        this.SelectedClassItem = this.Classes.FirstOrDefault(c => c.Id == classId);
        this.SelectedAnnotation = annotation;
        this.MarkProjectDirty();
    }

    private void ApplyProject(AnnotationProject loaded, bool markProjectDirty)
    {
        this.Project.Classes.Clear();
        this.Project.Classes.AddRange(loaded.Classes);
        this.Project.Images.Clear();
        this.Project.Images.AddRange(loaded.Images);
        this.SyncCollections();
        if (markProjectDirty)
        {
            this.MarkProjectDirty();
        }
    }

    private void MarkClassesAfterProjectLoad()
    {
        if (this.Classes.Count > 0)
        {
            this.MarkClassesDirty();
        }

        this.SaveClassesCommand.NotifyCanExecuteChanged();
    }

    private void MergeClasses(IEnumerable<LabelClass> incoming)
    {
        foreach (var c in incoming)
        {
            var existing = this.Classes.FirstOrDefault(x => x.Id == c.Id);
            if (existing is not null)
            {
                existing.Name = c.Name;
                existing.ColorArgb = c.ColorArgb;
            }
            else
            {
                this.Classes.Add(c);
            }
        }

        this.Project.Classes = this.Classes.ToList();
        this.SelectedClassItem = this.Classes.FirstOrDefault(c => c.Id == this.SelectedClassId);
        this.DeleteSelectedClassCommand.NotifyCanExecuteChanged();
        this.SaveClassesCommand.NotifyCanExecuteChanged();
    }

    private void ReplaceClasses(IEnumerable<LabelClass> incoming)
    {
        this.Classes.Clear();
        foreach (var c in incoming.OrderBy(c => c.Id))
        {
            this.Classes.Add(c);
        }

        this.Project.Classes = this.Classes.ToList();
        this.EnsureDefaultClass();
        this.DeleteSelectedClassCommand.NotifyCanExecuteChanged();
        this.SaveClassesCommand.NotifyCanExecuteChanged();
    }

    private bool CanReplaceClasses(List<LabelClass> incoming)
    {
        var ids = incoming.Select(c => c.Id).ToHashSet();
        return this.Project.Images.SelectMany(i => i.Annotations).All(a => ids.Contains(a.ClassId));
    }

    internal void AddImages(IEnumerable<string> paths)
    {
        this.EnsureDefaultClass();
        var added = 0;
        foreach (var path in paths)
        {
            if (this.Project.Images.Any(i => string.Equals(i.AbsolutePath, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var item = new ImageItem { AbsolutePath = path };
            this.Project.Images.Add(item);
            this.ImageRows.Add(new ImageRowViewModel(item));
            added++;
        }

        if (added > 0)
        {
            this.MarkProjectDirty();
            this.NotifyImageCountCommands();
        }

        if (added > 0 && this.SelectedRow is null && this.ImageRows.Count > 0)
        {
            this.SelectedRow = this.ImageRows[0];
        }

        this.StatusText = added > 0 ? $"Added {added} images" : "No new images";
        this.UpdateStatus();
    }

    private void SyncCollections()
    {
        this.Classes.Clear();
        foreach (var c in this.Project.Classes.OrderBy(c => c.Id))
        {
            this.Classes.Add(c);
        }

        this.ImageRows.Clear();
        foreach (var img in this.Project.Images)
        {
            this.ImageRows.Add(new ImageRowViewModel(img));
        }

        this.SelectedRow = this.ImageRows.Count > 0 ? this.ImageRows[0] : null;
        this.EnsureDefaultClass();
        this.SelectedClassItem = this.Classes.FirstOrDefault(c => c.Id == this.SelectedClassId);
        this.EditClassName = this.SelectedClassItem?.Name ?? string.Empty;
        this.UpdateStatus();
        this.NotifyImageCountCommands();
        this.DeleteSelectedClassCommand.NotifyCanExecuteChanged();
        this.SaveClassesCommand.NotifyCanExecuteChanged();
    }

    private void LoadCurrentImage()
    {
        var path = this.SelectedRow?.Item.AbsolutePath;
        if (this.CurrentBitmap is not null
            && path is not null
            && File.Exists(path)
            && string.Equals(path, this.loadedBitmapPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        this.CurrentBitmap?.Dispose();
        this.CurrentBitmap = null;
        this.loadedBitmapPath = null;
        this.HasCurrentImage = false;
        if (path is null || !File.Exists(path))
        {
            return;
        }

        using var stream = File.OpenRead(path);
        this.CurrentBitmap = new Bitmap(stream);
        this.loadedBitmapPath = path;
        this.HasCurrentImage = true;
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
    }

    private void UpdateStatus()
    {
        if (this.ImageRows.Count == 0)
        {
            this.StatusText = "No images loaded";
            return;
        }

        var idx = this.SelectedRow is null ? 0 : this.ImageRows.IndexOf(this.SelectedRow) + 1;
        this.StatusText = $"{idx} / {this.ImageRows.Count}";
    }

    private void EnsureDefaultClass()
    {
        if (this.Classes.Count == 0)
        {
            this.AddClass();
        }

        if (!this.Classes.Any(c => c.Id == this.SelectedClassId))
        {
            this.SelectedClassId = this.Classes[0].Id;
        }
    }

    private static readonly string[] DefaultColors =
    {
        "#FF4FC3F7", "#FFFFB74D", "#FF81C784", "#FFE57373", "#FFBA68C8", "#FF9575CD",
    };
}
