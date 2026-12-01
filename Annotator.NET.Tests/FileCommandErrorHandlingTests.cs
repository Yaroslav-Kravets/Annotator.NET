// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.ViewModels;
using Avalonia.Headless.XUnit;
using Xunit;

public class FileCommandErrorHandlingTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task Save_project_with_wrong_extension_shows_validation_error_and_stays_dirty()
    {
        using var scope = new AppIoTestScope();
        var badPath = InMemoryFileSystem.UnderRoot(scope.FileSystem, "project.json");
        var ui = new StubUserInteractionService();
        var vm = new MainViewModel();
        vm.AttachServices(new StubFileDialogService { SaveProjectPath = () => badPath }, ui);
        vm.AddClassCommand.Execute(null);

        await vm.SaveProjectCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not save project", ui.LastTitle);
        Assert.True(vm.IsDirty);
        Assert.Null(vm.ProjectFilePath);
        Assert.Equal("Save project failed", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Save_classes_with_wrong_extension_shows_validation_error_and_keeps_path()
    {
        using var scope = new AppIoTestScope();
        var badPath = InMemoryFileSystem.UnderRoot(scope.FileSystem, "classes.json");
        var ui = new StubUserInteractionService();
        var vm = new MainViewModel();
        vm.AttachServices(new StubFileDialogService { SaveClassesPath = badPath }, ui);
        vm.AddClassCommand.Execute(null);

        await vm.SaveClassesCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not export classes", ui.LastTitle);
        Assert.Null(vm.ClassesFilePath);
        Assert.Equal("Export classes failed", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Load_project_missing_file_shows_error_and_preserves_project()
    {
        using var scope = new AppIoTestScope();
        var missingPath = InMemoryFileSystem.UnderRoot(scope.FileSystem, "missing.annotator.json");
        var ui = new StubUserInteractionService();
        var vm = new MainViewModel();
        vm.AttachServices(new StubFileDialogService { LoadProjectPath = missingPath }, ui);
        vm.AddClassCommand.Execute(null);

        await vm.LoadProjectCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not load project", ui.LastTitle);
        Assert.Single(vm.Classes);
        Assert.Equal("Load project failed", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Load_classes_missing_file_shows_error_and_preserves_classes()
    {
        using var scope = new AppIoTestScope();
        var missingPath = InMemoryFileSystem.UnderRoot(scope.FileSystem, "missing.annotator-classes.json");
        var ui = new StubUserInteractionService();
        var vm = new MainViewModel();
        vm.AttachServices(new StubFileDialogService { LoadClassesPath = missingPath }, ui);
        vm.AddClassCommand.Execute(null);

        await vm.LoadClassesCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not import classes", ui.LastTitle);
        Assert.Single(vm.Classes);
        Assert.Equal("Import classes failed", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Export_yolo_into_source_folder_shows_error()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");
        var sourceImage = InMemoryFileSystem.PreparePath(fs, "out", "detect", "images", "train", "img.png");
        fs.File.WriteAllBytes(sourceImage, TinyPng);

        var ui = new StubUserInteractionService();
        var vm = new MainViewModel();
        vm.AttachServices(new StubFileDialogService { ExportFolderPath = exportRoot }, ui);
        vm.AddImages([sourceImage]);

        await vm.ExportYoloCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not export YOLO dataset", ui.LastTitle);
        Assert.Equal("YOLO export failed", vm.StatusText);
    }
}
