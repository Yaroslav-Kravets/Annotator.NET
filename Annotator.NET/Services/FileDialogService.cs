using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Annotator.NET.Services;

public sealed class FileDialogService : IFileDialogService
{
    private readonly TopLevel _host;
    private string? _lastProjectFolder;

    public FileDialogService(TopLevel host) => _host = host;

    public async Task<IReadOnlyList<string>> PickImageFilesAsync()
    {
        var files = await _host.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open images",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.jpg", "*.jpeg", "*.png", "*.bmp"] }]
        });
        return files.Select(f => f.Path.LocalPath).ToList();
    }

    public async Task<string?> PickFolderAsync()
    {
        var folders = await _host.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Open image folder",
            AllowMultiple = false
        });
        return folders.Count > 0 ? folders[0].Path.LocalPath : null;
    }

    public async Task<string?> SaveProjectPathAsync(string? suggestedBaseName, string? currentProjectPath = null)
    {
        var startFolder = await ResolveProjectStartFolderAsync(currentProjectPath);
        var file = await _host.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save project",
            SuggestedFileName = (suggestedBaseName ?? "untitled") + FileFormat.ProjectExtension,
            DefaultExtension = "annotator.json",
            FileTypeChoices = [new FilePickerFileType("Annotator project") { Patterns = ["*.annotator.json"] }],
            SuggestedStartLocation = startFolder,
        });
        var path = file?.Path.LocalPath;
        RememberProjectFolder(path);
        return path;
    }

    public async Task<string?> LoadProjectPathAsync(string? currentProjectPath = null)
    {
        var startFolder = await ResolveProjectStartFolderAsync(currentProjectPath);
        var files = await _host.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Load project",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Annotator project") { Patterns = ["*.annotator.json"] }],
            SuggestedStartLocation = startFolder,
        });
        var path = files.Count > 0 ? files[0].Path.LocalPath : null;
        RememberProjectFolder(path);
        return path;
    }

    public async Task<string?> SaveClassesPathAsync(string? suggestedBaseName)
    {
        var file = await _host.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save classes",
            SuggestedFileName = (suggestedBaseName ?? "untitled") + FileFormat.ClassesExtension,
            DefaultExtension = "annotator-classes.json",
            FileTypeChoices = [new FilePickerFileType("Annotator classes") { Patterns = ["*.annotator-classes.json"] }]
        });
        return file?.Path.LocalPath;
    }

    public async Task<string?> LoadClassesPathAsync()
    {
        var files = await _host.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Load classes",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Annotator classes") { Patterns = ["*.annotator-classes.json"] }]
        });
        return files.Count > 0 ? files[0].Path.LocalPath : null;
    }

    public async Task<string?> PickExportFolderAsync()
    {
        var folders = await _host.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Export YOLO dataset",
            AllowMultiple = false
        });
        return folders.Count > 0 ? folders[0].Path.LocalPath : null;
    }

    public async Task<string?> PickDataYamlAsync()
    {
        var files = await _host.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import YOLO data.yaml",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("YAML") { Patterns = ["*.yaml", "*.yml"] }]
        });
        return files.Count > 0 ? files[0].Path.LocalPath : null;
    }

    private async Task<IStorageFolder?> ResolveProjectStartFolderAsync(string? currentProjectPath)
    {
        var dir = DirectoryFromPath(currentProjectPath) ?? _lastProjectFolder;
        if (string.IsNullOrEmpty(dir))
            return null;
        return await _host.StorageProvider.TryGetFolderFromPathAsync(dir);
    }

    private void RememberProjectFolder(string? filePath)
    {
        var dir = DirectoryFromPath(filePath);
        if (!string.IsNullOrEmpty(dir))
            _lastProjectFolder = dir;
    }

    private static string? DirectoryFromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        var dir = Path.GetDirectoryName(path);
        return string.IsNullOrEmpty(dir) ? null : dir;
    }
}