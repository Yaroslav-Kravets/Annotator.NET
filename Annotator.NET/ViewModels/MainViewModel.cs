using System.Collections.ObjectModel;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Annotator.NET.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private IFileDialogService? _dialogs;
    private IUserInteractionService? _ui;

    public AnnotationProject Project { get; } = new();

    public ObservableCollection<ImageRowViewModel> ImageRows { get; } = new();
    public ObservableCollection<LabelClass> Classes { get; } = new();
    public ObservableCollection<Annotation> CurrentAnnotations { get; } = new();

    [ObservableProperty] private ImageRowViewModel? _selectedRow;
    [ObservableProperty] private Bitmap? _currentBitmap;
    [ObservableProperty] private int _selectedClassId;
    [ObservableProperty] private LabelClass? _selectedClassItem;
    [ObservableProperty] private string _editClassName = string.Empty;
    [ObservableProperty] private EditorTool _currentTool = EditorTool.Box;
    [ObservableProperty] private Annotation? _selectedAnnotation;
    [ObservableProperty] private string _statusText = "Ready";
    [ObservableProperty] private string? _projectFilePath;
    [ObservableProperty] private string? _classesFilePath;

    public void AttachServices(IFileDialogService dialogs, IUserInteractionService ui)
    {
        _dialogs = dialogs;
        _ui = ui;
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
    private void ShowManual() => ShowManualRequested?.Invoke(this, EventArgs.Empty);

    public event EventHandler? ShowManualRequested;

    [RelayCommand]
    private async Task OpenFilesAsync()
    {
        if (_dialogs is null) return;
        AddImages(ImageFileScanner.FromFiles(await _dialogs.PickImageFilesAsync()));
    }

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        if (_dialogs is null) return;
        var folder = await _dialogs.PickFolderAsync();
        if (folder is not null)
            AddImages(ImageFileScanner.FromFolder(folder));
    }

    [RelayCommand]
    private async Task SaveProjectAsync()
    {
        if (_dialogs is null) return;
        Project.Classes = Classes.ToList();
        if (!string.IsNullOrWhiteSpace(ProjectFilePath))
        {
            ProjectStore.Save(Project, ProjectFilePath);
            StatusText = $"Saved {ProjectFilePath}";
            return;
        }

        var baseName = FileFormat.SuggestedBaseName(ProjectFilePath, "untitled", FileFormat.ProjectExtension);
        var path = await _dialogs.SaveProjectPathAsync(baseName, ProjectFilePath);
        if (path is null) return;
        ProjectStore.Save(Project, path);
        ProjectFilePath = path;
        StatusText = $"Saved {path}";
    }

    [RelayCommand]
    private async Task LoadProjectAsync()
    {
        if (_dialogs is null || _ui is null) return;
        var path = await _dialogs.LoadProjectPathAsync(ProjectFilePath);
        if (path is null) return;
        try
        {
            var (loaded, validation) = ProjectStore.Load(path);
            ApplyProject(loaded);
            ProjectFilePath = path;
            var msg = validation.Warnings.Count > 0
                ? $"Loaded with {validation.Warnings.Count} warning(s)."
                : $"Loaded {path}";
            StatusText = msg;
            if (validation.Warnings.Count > 0)
                await _ui.ShowValidationAsync("Load project — warnings", validation);
        }
        catch (ProjectValidationException ex)
        {
            await _ui.ShowValidationAsync("Could not load project", ex.Result);
        }
    }

    [RelayCommand]
    private async Task SaveClassesAsync()
    {
        if (_dialogs is null) return;
        Project.Classes = Classes.ToList();
        var baseName = FileFormat.SuggestedBaseName(ClassesFilePath, "untitled", FileFormat.ClassesExtension);
        var path = await _dialogs.SaveClassesPathAsync(baseName);
        if (path is null) return;
        ClassStore.Save(Classes, path);
        ClassesFilePath = path;
        StatusText = $"Saved classes to {path}";
    }

    [RelayCommand]
    private async Task LoadClassesAsync()
    {
        if (_dialogs is null || _ui is null) return;
        var path = await _dialogs.LoadClassesPathAsync();
        if (path is null) return;
        try
        {
            var (file, validation) = ClassStore.Load(path);
            var replace = await _ui.ConfirmAsync(
                "Load classes",
                "Replace all existing classes? (Yes = replace, No = merge by id)");
            if (replace)
            {
                if (!CanReplaceClasses(file.Classes))
                {
                    var vr = new ValidationResult();
                    vr.AddError("Cannot replace: some annotations use class ids that are not in this file.");
                    await _ui.ShowValidationAsync("Load classes", vr);
                    return;
                }
                ReplaceClasses(file.Classes);
            }
            else
                MergeClasses(file.Classes);
            ClassesFilePath = path;
            StatusText = $"Loaded classes from {path}";
            if (validation.Warnings.Count > 0)
                await _ui.ShowValidationAsync("Load classes — warnings", validation);
        }
        catch (ProjectValidationException ex)
        {
            await _ui.ShowValidationAsync("Could not load classes", ex.Result);
        }
    }

    [RelayCommand]
    private void ApplyClassRename()
    {
        if (SelectedClassItem is null || string.IsNullOrWhiteSpace(EditClassName)) return;
        SelectedClassItem.Name = EditClassName.Trim();
        var idx = Classes.IndexOf(SelectedClassItem);
        if (idx >= 0)
            Classes[idx] = SelectedClassItem;
        Project.Classes = Classes.ToList();
    }

    [RelayCommand]
    private async Task DeleteSelectedClassAsync()
    {
        if (SelectedClassItem is null || _ui is null) return;
        var id = SelectedClassItem.Id;
        if (Project.Images.SelectMany(i => i.Annotations).Any(a => a.ClassId == id))
        {
            var vr = new ValidationResult();
            vr.AddError("Cannot delete: annotations still use this class.");
            await _ui.ShowValidationAsync("Delete class", vr);
            return;
        }
        var ok = await _ui.ConfirmAsync(
            "Delete class",
            $"Delete class \"{SelectedClassItem.Name}\"?");
        if (!ok)
            return;
        Classes.Remove(SelectedClassItem);
        Project.Classes = Classes.ToList();
        EnsureDefaultClass();
    }

    [RelayCommand]
    private async Task ExportYoloAsync()
    {
        if (_dialogs is null) return;
        var folder = await _dialogs.PickExportFolderAsync();
        if (folder is null) return;
        Project.Classes = Classes.ToList();
        YoloExporter.Export(Project, folder);
        StatusText = $"Exported YOLO dataset to {folder}";
    }

    [RelayCommand]
    private async Task ImportYoloAsync()
    {
        if (_dialogs is null) return;
        var yaml = await _dialogs.PickDataYamlAsync();
        if (yaml is null) return;
        var imported = YoloImporter.ImportFromDataYaml(yaml);
        ApplyProject(imported);
        ProjectFilePath = null;
        StatusText = $"Imported {Project.Images.Count} images from {yaml}";
    }

    [RelayCommand]
    private void AddClass()
    {
        var nextId = Classes.Count == 0 ? 0 : Classes.Max(c => c.Id) + 1;
        var cls = new LabelClass { Id = nextId, Name = $"class{nextId}", ColorArgb = DefaultColors[nextId % DefaultColors.Length] };
        Classes.Add(cls);
        Project.Classes = Classes.ToList();
        SelectedClassId = cls.Id;
        SelectedClassItem = cls;
    }

    [RelayCommand]
    private void PreviousImage()
    {
        if (ImageRows.Count == 0) return;
        var idx = SelectedRow is null ? 0 : ImageRows.IndexOf(SelectedRow);
        SelectedRow = ImageRows[(idx - 1 + ImageRows.Count) % ImageRows.Count];
    }

    [RelayCommand]
    private void NextImage()
    {
        if (ImageRows.Count == 0) return;
        var idx = SelectedRow is null ? 0 : ImageRows.IndexOf(SelectedRow);
        SelectedRow = ImageRows[(idx + 1) % ImageRows.Count];
    }

    [RelayCommand]
    private void SetSplitTrain()
    {
        if (SelectedRow is null) return;
        SelectedRow.Item.Split = DatasetSplit.Train;
        RefreshImageRow(SelectedRow);
    }

    [RelayCommand]
    private void SetSplitVal()
    {
        if (SelectedRow is null) return;
        SelectedRow.Item.Split = DatasetSplit.Val;
        RefreshImageRow(SelectedRow);
    }

    [RelayCommand]
    private async Task DeleteSelectedAnnotationAsync()
    {
        if (_ui is null)
            return;
        if (SelectedRow is null || SelectedAnnotation is null)
        {
            var vr = new ValidationResult();
            vr.AddError("Select an annotation to delete.");
            await _ui.ShowValidationAsync("Delete annotation", vr);
            return;
        }

        var ok = await _ui.ConfirmAsync(
            "Delete annotation",
            "Remove this annotation from the current image?");
        if (!ok)
            return;

        SelectedRow.Item.Annotations.Remove(SelectedAnnotation);
        SelectedAnnotation = null;
        RefreshCurrentAnnotations();
        RefreshImageRow(SelectedRow);
    }

    public void CommitAnnotation(Annotation annotation)
    {
        if (SelectedRow is null) return;
        annotation.ClassId = SelectedClassId;
        SelectedRow.Item.Annotations.Add(annotation);
        RefreshCurrentAnnotations();
        RefreshImageRow(SelectedRow);
    }

    public void SelectAnnotation(Annotation? annotation) => SelectedAnnotation = annotation;

    public void ChangeAnnotationClass(Annotation annotation, int classId)
    {
        if (SelectedRow is null)
            return;
        if (!Classes.Any(c => c.Id == classId))
            return;

        annotation.ClassId = classId;
        SelectedClassId = classId;
        SelectedClassItem = Classes.FirstOrDefault(c => c.Id == classId);
        SelectedAnnotation = annotation;
        RefreshImageRow(SelectedRow);
    }

    private void ApplyProject(AnnotationProject loaded)
    {
        Project.Classes.Clear();
        Project.Classes.AddRange(loaded.Classes);
        Project.Images.Clear();
        Project.Images.AddRange(loaded.Images);
        SyncCollections();
    }

    private void MergeClasses(IEnumerable<LabelClass> incoming)
    {
        foreach (var c in incoming)
        {
            var existing = Classes.FirstOrDefault(x => x.Id == c.Id);
            if (existing is not null)
            {
                existing.Name = c.Name;
                existing.ColorArgb = c.ColorArgb;
            }
            else
                Classes.Add(c);
        }
        Project.Classes = Classes.ToList();
        SelectedClassItem = Classes.FirstOrDefault(c => c.Id == SelectedClassId);
    }

    private void ReplaceClasses(IEnumerable<LabelClass> incoming)
    {
        Classes.Clear();
        foreach (var c in incoming.OrderBy(c => c.Id))
            Classes.Add(c);
        Project.Classes = Classes.ToList();
        EnsureDefaultClass();
    }


    private bool CanReplaceClasses(List<LabelClass> incoming)
    {
        var ids = incoming.Select(c => c.Id).ToHashSet();
        return Project.Images.SelectMany(i => i.Annotations).All(a => ids.Contains(a.ClassId));
    }

    private void AddImages(IEnumerable<string> paths)
    {
        EnsureDefaultClass();
        var added = 0;
        foreach (var path in paths)
        {
            if (Project.Images.Any(i => string.Equals(i.AbsolutePath, path, StringComparison.OrdinalIgnoreCase)))
                continue;
            var item = new ImageItem { AbsolutePath = path };
            Project.Images.Add(item);
            ImageRows.Add(new ImageRowViewModel(item));
            added++;
        }
        if (added > 0 && SelectedRow is null && ImageRows.Count > 0)
            SelectedRow = ImageRows[0];
        StatusText = added > 0 ? $"Added {added} images" : "No new images";
        UpdateStatus();
    }

    private void SyncCollections()
    {
        Classes.Clear();
        foreach (var c in Project.Classes.OrderBy(c => c.Id))
            Classes.Add(c);
        ImageRows.Clear();
        foreach (var img in Project.Images)
            ImageRows.Add(new ImageRowViewModel(img));
        SelectedRow = ImageRows.Count > 0 ? ImageRows[0] : null;
        EnsureDefaultClass();
        SelectedClassItem = Classes.FirstOrDefault(c => c.Id == SelectedClassId);
        EditClassName = SelectedClassItem?.Name ?? string.Empty;
        UpdateStatus();
    }

    private void LoadCurrentImage()
    {
        CurrentBitmap?.Dispose();
        CurrentBitmap = null;
        if (SelectedRow is null || !File.Exists(SelectedRow.Item.AbsolutePath))
            return;
        using var stream = File.OpenRead(SelectedRow.Item.AbsolutePath);
        CurrentBitmap = new Bitmap(stream);
    }

    private void RefreshCurrentAnnotations()
    {
        CurrentAnnotations.Clear();
        if (SelectedRow is null) return;
        foreach (var a in SelectedRow.Item.Annotations)
            CurrentAnnotations.Add(a);
    }

    private void RefreshImageRow(ImageRowViewModel row)
    {
        var idx = ImageRows.IndexOf(row);
        if (idx >= 0)
        {
            ImageRows[idx] = new ImageRowViewModel(row.Item);
            SelectedRow = ImageRows[idx];
        }
    }

    private void UpdateStatus()
    {
        if (ImageRows.Count == 0)
        {
            StatusText = "No images loaded";
            return;
        }
        var idx = SelectedRow is null ? 0 : ImageRows.IndexOf(SelectedRow) + 1;
        StatusText = $"{idx} / {ImageRows.Count}";
    }

    private void EnsureDefaultClass()
    {
        if (Classes.Count == 0)
            AddClass();
        if (!Classes.Any(c => c.Id == SelectedClassId))
            SelectedClassId = Classes[0].Id;
    }

    private static readonly string[] DefaultColors =
    {
        "#FF4FC3F7", "#FFFFB74D", "#FF81C784", "#FFE57373", "#FFBA68C8", "#FF9575CD"
    };
}
