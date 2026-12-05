// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using Avalonia.Controls;
using Avalonia.Platform.Storage;

public sealed class FileDialogService : IFileDialogService
{
    private readonly TopLevel host;
    private string? lastProjectFolder;

    public FileDialogService(TopLevel host)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.host = host;
    }

    public async Task<IReadOnlyList<string>> PickImageFilesAsync()
    {
        var files = await this.host.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open images",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.jpg", "*.jpeg", "*.png", "*.bmp"] }],
        });
        return files.Select(f => f.Path.LocalPath).ToList();
    }

    public async Task<string?> PickFolderAsync()
    {
        var folders = await this.host.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Open image folder",
            AllowMultiple = false,
        });
        return folders.Count > 0 ? folders[0].Path.LocalPath : null;
    }

    public async Task<string?> SaveProjectPathAsync(string? suggestedBaseName, string? currentProjectPath = null)
    {
        var startFolder = await this.ResolveProjectStartFolderAsync(currentProjectPath);
        var file = await this.host.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save project",
            SuggestedFileName = (suggestedBaseName ?? "untitled") + FileFormat.ProjectExtension,
            DefaultExtension = "annotator.json",
            FileTypeChoices = [new FilePickerFileType($"{AppBranding.DisplayName} project") { Patterns = ["*.annotator.json"] }],
            SuggestedStartLocation = startFolder,
        });
        var path = file?.Path.LocalPath;
        if (path is not null)
        {
            path = FileFormat.AppendExtensionIfMissing(path, FileFormat.ProjectExtension);
            this.RememberProjectFolder(path);
        }

        return path;
    }

    public async Task<string?> LoadProjectPathAsync(string? currentProjectPath = null)
    {
        var startFolder = await this.ResolveProjectStartFolderAsync(currentProjectPath);
        var files = await this.host.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Load project",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType($"{AppBranding.DisplayName} project") { Patterns = ["*.annotator.json"] }],
            SuggestedStartLocation = startFolder,
        });
        var path = files.Count > 0 ? files[0].Path.LocalPath : null;
        this.RememberProjectFolder(path);
        return path;
    }

    public async Task<string?> SaveClassesPathAsync(string? suggestedBaseName)
    {
        var file = await this.host.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export classes",
            SuggestedFileName = (suggestedBaseName ?? "untitled") + FileFormat.ClassesExtension,
            DefaultExtension = "annotator-classes.json",
            FileTypeChoices = [new FilePickerFileType($"{AppBranding.DisplayName} classes") { Patterns = ["*.annotator-classes.json"] }],
        });
        var path = file?.Path.LocalPath;
        return path is null
            ? null
            : FileFormat.AppendExtensionIfMissing(path, FileFormat.ClassesExtension);
    }

    public async Task<string?> LoadClassesPathAsync()
    {
        var files = await this.host.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import classes",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType($"{AppBranding.DisplayName} classes") { Patterns = ["*.annotator-classes.json"] }],
        });
        return files.Count > 0 ? files[0].Path.LocalPath : null;
    }

    public async Task<string?> PickExportFolderAsync()
    {
        var folders = await this.host.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Export YOLO dataset",
            AllowMultiple = false,
        });
        return folders.Count > 0 ? folders[0].Path.LocalPath : null;
    }

    public async Task<string?> PickDataYamlAsync()
    {
        var files = await this.host.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import YOLO data.yaml",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("YAML") { Patterns = ["*.yaml", "*.yml"] }],
        });
        return files.Count > 0 ? files[0].Path.LocalPath : null;
    }

    private async Task<IStorageFolder?> ResolveProjectStartFolderAsync(string? currentProjectPath)
    {
        var dir = DirectoryFromPath(currentProjectPath) ?? this.lastProjectFolder;
        if (string.IsNullOrEmpty(dir))
        {
            return null;
        }

        return await this.host.StorageProvider.TryGetFolderFromPathAsync(dir);
    }

    private void RememberProjectFolder(string? filePath)
    {
        var dir = DirectoryFromPath(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            this.lastProjectFolder = dir;
        }
    }

    private static string? DirectoryFromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var dir = Path.GetDirectoryName(path);
        return string.IsNullOrEmpty(dir) ? null : dir;
    }
}
