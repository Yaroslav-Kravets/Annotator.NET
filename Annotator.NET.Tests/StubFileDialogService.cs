// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Services;

internal sealed class StubFileDialogService : IFileDialogService
{
    public Func<string?>? SaveProjectPath { get; set; }

    public Task<IReadOnlyList<string>> PickImageFilesAsync() =>
        Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());

    public Task<string?> PickFolderAsync() => Task.FromResult<string?>(null);

    public Task<string?> SaveProjectPathAsync(string? suggestedBaseName, string? currentProjectPath = null) =>
        Task.FromResult(this.SaveProjectPath?.Invoke());

    public Task<string?> LoadProjectPathAsync(string? currentProjectPath = null) =>
        Task.FromResult<string?>(null);

    public Task<string?> SaveClassesPathAsync(string? suggestedBaseName) =>
        Task.FromResult<string?>(null);

    public string? LoadClassesPath { get; set; }

    public Task<string?> LoadClassesPathAsync() => Task.FromResult(this.LoadClassesPath);

    public Task<string?> PickExportFolderAsync() => Task.FromResult<string?>(null);

    public string? DataYamlPath { get; set; }

    public Task<string?> PickDataYamlAsync() => Task.FromResult(this.DataYamlPath);
}
