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

    public void AttachServices(IFileDialogService dialogs, IUserInteractionService ui)
    {
        this.dialogs = dialogs;
        this.ui = ui;
    }

    partial void OnSelectedRowChanged(ImageRowViewModel? value)
    {
        LoadCurrentImage();
        RefreshCurrentAnnotations();
        UpdateStatus();
    }

    partial void OnSelectedClassItemChanged(LabelClass? value)
    {
        EditClassName = value?.Name ?? string.Empty;
        if (value is not null)
            SelectedClassId = value.Id;
    }

    partial void OnSelectedClassIdChanged(int value)
    {
        if (SelectedClassItem?.Id != value)
            SelectedClassItem = Classes.FirstOrDefault(c => c.Id == value);
        EnsureDefaultClass();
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

    [RelayCommand]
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
            this.ApplyProject(loaded);
            this.ProjectFilePath = path;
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

    [RelayCommand]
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

    [RelayCommand]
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
    }

    [RelayCommand]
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
        this.EnsureDefaultClass();
    }

    [RelayCommand]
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
        this.ApplyProject(imported);
        this.ProjectFilePath = null;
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
    }

    [RelayCommand]
    private void PreviousImage()
    {
        if (this.ImageRows.Count == 0)
        {
            return;
        }

        var idx = this.SelectedRow is null ? 0 : this.ImageRows.IndexOf(this.SelectedRow);
        this.SelectedRow = this.ImageRows[(idx - 1 + this.ImageRows.Count) % this.ImageRows.Count];
    }

    [RelayCommand]
    private void NextImage()
    {
        if (this.ImageRows.Count == 0)
        {
            return;
        }

        var idx = this.SelectedRow is null ? 0 : this.ImageRows.IndexOf(this.SelectedRow);
        this.SelectedRow = this.ImageRows[(idx + 1) % this.ImageRows.Count];
    }

    [RelayCommand]
    private void SetSplitTrain()
    {
        if (this.SelectedRow is null)
        {
            return;
        }

        this.SelectedRow.Item.Split = DatasetSplit.Train;
        this.RefreshImageRow(this.SelectedRow);
    }

    [RelayCommand]
    private void SetSplitVal()
    {
        if (this.SelectedRow is null)
        {
            return;
        }

        this.SelectedRow.Item.Split = DatasetSplit.Val;
        this.RefreshImageRow(this.SelectedRow);
    }

    [RelayCommand]
    private async Task DeleteSelectedAnnotationAsync()
    {
        if (this.ui is null)
        {
            return;
        }

        if (this.SelectedRow is null || this.SelectedAnnotation is null)
        {
            var vr = new ValidationResult();
            vr.AddError("Select an annotation to delete.");
            await this.ui.ShowValidationAsync("Delete annotation", vr);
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
        this.RefreshImageRow(this.SelectedRow);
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
        this.RefreshImageRow(this.SelectedRow);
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
        this.RefreshImageRow(this.SelectedRow);
    }

    private void ApplyProject(AnnotationProject loaded)
    {
        this.Project.Classes.Clear();
        this.Project.Classes.AddRange(loaded.Classes);
        this.Project.Images.Clear();
        this.Project.Images.AddRange(loaded.Images);
        this.SyncCollections();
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
    }

    private bool CanReplaceClasses(List<LabelClass> incoming)
    {
        var ids = incoming.Select(c => c.Id).ToHashSet();
        return this.Project.Images.SelectMany(i => i.Annotations).All(a => ids.Contains(a.ClassId));
    }

    private void AddImages(IEnumerable<string> paths)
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
    }

    private void LoadCurrentImage()
    {
        this.CurrentBitmap?.Dispose();
        this.CurrentBitmap = null;
        if (this.SelectedRow is null || !File.Exists(this.SelectedRow.Item.AbsolutePath))
        {
            return;
        }

        using var stream = File.OpenRead(this.SelectedRow.Item.AbsolutePath);
        this.CurrentBitmap = new Bitmap(stream);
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

    private void RefreshImageRow(ImageRowViewModel row)
    {
        var idx = this.ImageRows.IndexOf(row);
        if (idx >= 0)
        {
            this.ImageRows[idx] = new ImageRowViewModel(row.Item);
            this.SelectedRow = this.ImageRows[idx];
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
