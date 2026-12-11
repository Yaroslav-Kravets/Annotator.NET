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
    private static readonly string[] ImagePatterns =
    [
        "*.jpg",
        "*.jpeg",
        "*.png",
        "*.bmp",
        "*.JPG",
        "*.JPEG",
        "*.PNG",
        "*.BMP",
    ];

    private static readonly string[] ImageMimeTypes =
    [
        "image/jpeg",
        "image/png",
        "image/bmp",
    ];

    private static readonly string[] YamlPatterns =
    [
        "*.yaml",
        "*.yml",
        "*.YAML",
        "*.YML",
    ];

    private static readonly string[] YamlMimeTypes =
    [
        "application/yaml",
        "application/x-yaml",
        "text/yaml",
        "text/x-yaml",
    ];

    private readonly IStorageProvider storage;
    private string? lastProjectFolder;

    public FileDialogService(TopLevel host)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.storage = host.StorageProvider;
    }

    internal FileDialogService(IStorageProvider storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        this.storage = storage;
    }

    public async Task<IReadOnlyList<string>> PickImageFilesAsync()
    {
        var files = await this.storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open images",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Images")
                {
                    Patterns = ImagePatterns,
                    MimeTypes = ImageMimeTypes,
                },
            ],
        });
        try
        {
            var paths = new List<string>(files.Count);
            foreach (var file in files)
            {
                var path = file.TryGetLocalPath();
                if (path is not null)
                {
                    paths.Add(path);
                }
            }

            return paths;
        }
        finally
        {
            DisposeItems(files);
        }
    }

    public async Task<string?> PickFolderAsync()
    {
        var folders = await this.storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Open image folder",
            AllowMultiple = false,
        });
        try
        {
            return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        }
        finally
        {
            DisposeItems(folders);
        }
    }

    public async Task<string?> SaveProjectPathAsync(string? suggestedBaseName, string? currentProjectPath = null)
    {
        var startFolder = await this.ResolveProjectStartFolderAsync(currentProjectPath);
        try
        {
            var file = await this.storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save project",
                SuggestedFileName = (suggestedBaseName ?? "untitled") + FileFormat.ProjectExtension,
                DefaultExtension = "annotator.json",
                FileTypeChoices = [new FilePickerFileType($"{AppBranding.DisplayName} project") { Patterns = ["*.annotator.json"] }],
                SuggestedStartLocation = startFolder,
            });
            try
            {
                var path = file?.TryGetLocalPath();
                if (path is not null)
                {
                    path = FileFormat.AppendExtensionIfMissing(path, FileFormat.ProjectExtension);
                    this.RememberProjectFolder(path);
                }

                return path;
            }
            finally
            {
                file?.Dispose();
            }
        }
        finally
        {
            startFolder?.Dispose();
        }
    }

    public async Task<string?> LoadProjectPathAsync(string? currentProjectPath = null)
    {
        var startFolder = await this.ResolveProjectStartFolderAsync(currentProjectPath);
        try
        {
            var files = await this.storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Load project",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType($"{AppBranding.DisplayName} project") { Patterns = ["*.annotator.json"] }],
                SuggestedStartLocation = startFolder,
            });
            try
            {
                var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
                this.RememberProjectFolder(path);
                return path;
            }
            finally
            {
                DisposeItems(files);
            }
        }
        finally
        {
            startFolder?.Dispose();
        }
    }

    public async Task<string?> SaveClassesPathAsync(string? suggestedBaseName)
    {
        var file = await this.storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export classes",
            SuggestedFileName = (suggestedBaseName ?? "untitled") + FileFormat.ClassesExtension,
            DefaultExtension = "annotator-classes.json",
            FileTypeChoices = [new FilePickerFileType($"{AppBranding.DisplayName} classes") { Patterns = ["*.annotator-classes.json"] }],
        });
        try
        {
            var path = file?.TryGetLocalPath();
            return path is null
                ? null
                : FileFormat.AppendExtensionIfMissing(path, FileFormat.ClassesExtension);
        }
        finally
        {
            file?.Dispose();
        }
    }

    public async Task<string?> LoadClassesPathAsync()
    {
        var files = await this.storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import classes",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType($"{AppBranding.DisplayName} classes") { Patterns = ["*.annotator-classes.json"] }],
        });
        try
        {
            return files.Count > 0 ? files[0].TryGetLocalPath() : null;
        }
        finally
        {
            DisposeItems(files);
        }
    }

    public async Task<string?> PickExportFolderAsync()
    {
        var folders = await this.storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Export YOLO dataset",
            AllowMultiple = false,
        });
        try
        {
            return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        }
        finally
        {
            DisposeItems(folders);
        }
    }

    public async Task<string?> PickDataYamlAsync()
    {
        var files = await this.storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import YOLO data.yaml",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("YAML")
                {
                    Patterns = YamlPatterns,
                    MimeTypes = YamlMimeTypes,
                },
            ],
        });
        try
        {
            return files.Count > 0 ? files[0].TryGetLocalPath() : null;
        }
        finally
        {
            DisposeItems(files);
        }
    }

    private async Task<IStorageFolder?> ResolveProjectStartFolderAsync(string? currentProjectPath)
    {
        var dir = DirectoryFromPath(currentProjectPath) ?? this.lastProjectFolder;
        if (string.IsNullOrEmpty(dir) || !Path.IsPathRooted(dir))
        {
            return null;
        }

        try
        {
            return await this.storage.TryGetFolderFromPathAsync(dir);
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    private void RememberProjectFolder(string? filePath)
    {
        var dir = DirectoryFromPath(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            this.lastProjectFolder = dir;
        }
    }

    private static void DisposeItems(IEnumerable<IStorageItem>? items)
    {
        if (items is null)
        {
            return;
        }

        foreach (var item in items)
        {
            item?.Dispose();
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
