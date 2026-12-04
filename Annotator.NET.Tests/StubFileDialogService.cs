// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Services;

internal sealed class StubFileDialogService : IFileDialogService
{
    public Func<IReadOnlyList<string>>? PickImageFiles { get; set; }

    public Func<string?>? PickFolder { get; set; }

    public Func<string?>? SaveProjectPath { get; set; }

    public string? LoadProjectPath { get; set; }

    public string? SaveClassesPath { get; set; }

    public string? LoadClassesPath { get; set; }

    public string? ExportFolderPath { get; set; }

    public string? DataYamlPath { get; set; }

    public Task<IReadOnlyList<string>> PickImageFilesAsync() =>
        Task.FromResult(this.PickImageFiles?.Invoke() ?? Array.Empty<string>());

    public Task<string?> PickFolderAsync() => Task.FromResult(this.PickFolder?.Invoke());

    public Task<string?> SaveProjectPathAsync(string? suggestedBaseName, string? currentProjectPath = null) =>
        Task.FromResult(this.SaveProjectPath?.Invoke());

    public Task<string?> LoadProjectPathAsync(string? currentProjectPath = null) =>
        Task.FromResult(this.LoadProjectPath);

    public Task<string?> SaveClassesPathAsync(string? suggestedBaseName) =>
        Task.FromResult(this.SaveClassesPath);

    public Task<string?> LoadClassesPathAsync() => Task.FromResult(this.LoadClassesPath);

    public Task<string?> PickExportFolderAsync() => Task.FromResult(this.ExportFolderPath);

    public Task<string?> PickDataYamlAsync() => Task.FromResult(this.DataYamlPath);
}
