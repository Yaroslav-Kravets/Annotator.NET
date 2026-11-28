// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

public interface IFileDialogService
{
    Task<IReadOnlyList<string>> PickImageFilesAsync();

    Task<string?> PickFolderAsync();

    Task<string?> SaveProjectPathAsync(string? suggestedBaseName, string? currentProjectPath = null);

    Task<string?> LoadProjectPathAsync(string? currentProjectPath = null);

    Task<string?> SaveClassesPathAsync(string? suggestedBaseName);

    Task<string?> LoadClassesPathAsync();

    Task<string?> PickExportFolderAsync();

    Task<string?> PickDataYamlAsync();
}
