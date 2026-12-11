// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Annotator.NET.ViewModels;
using Annotator.NET.Views;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Xunit;

public class UnsavedChangesGuardTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task Load_project_when_dirty_aborts_on_cancel()
    {
        using var scope = new TestFileSystemScope();
        var otherPath = SaveSampleProject(scope, "other.annotator.json", "otherClass");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Cancel };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { LoadProjectPath = otherPath }, ui);
        vm.AddClassCommand.Execute(null);

        await vm.LoadProjectCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.Equal("Load project", ui.LastUnsavedChangesTitle);
        Assert.True(vm.IsDirty);
        Assert.Single(vm.Classes);
        Assert.Equal("class0", vm.Classes[0].Name);
        Assert.Null(vm.ProjectFilePath);
    }

    [AvaloniaFact]
    public async Task Load_project_when_dirty_loads_new_project_on_discard()
    {
        using var scope = new TestFileSystemScope();
        var otherPath = SaveSampleProject(scope, "other.annotator.json", "otherClass");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Discard };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { LoadProjectPath = otherPath }, ui);
        vm.AddClassCommand.Execute(null);

        await vm.LoadProjectCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.False(vm.IsDirty);
        Assert.Single(vm.Classes);
        Assert.Equal("otherClass", vm.Classes[0].Name);
        Assert.Equal(otherPath, vm.ProjectFilePath);
    }

    [AvaloniaFact]
    public async Task Load_project_when_dirty_saves_before_loading_on_save()
    {
        using var scope = new TestFileSystemScope();
        var currentSavePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "current.annotator.json");
        var otherPath = SaveSampleProject(scope, "other.annotator.json", "otherClass");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Save };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService
            {
                SaveProjectPath = () => currentSavePath,
                LoadProjectPath = otherPath,
            },
            ui);
        vm.AddClassCommand.Execute(null);

        await vm.LoadProjectCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.True(scope.FileSystem.File.Exists(currentSavePath));
        var (savedCurrent, _) = ProjectStore.Load(scope.FileSystem, currentSavePath);
        Assert.Single(savedCurrent.Classes);
        Assert.Equal("class0", savedCurrent.Classes[0].Name);

        Assert.False(vm.IsDirty);
        Assert.Single(vm.Classes);
        Assert.Equal("otherClass", vm.Classes[0].Name);
        Assert.Equal(otherPath, vm.ProjectFilePath);
    }

    [AvaloniaFact]
    public async Task Load_project_when_dirty_aborts_when_save_is_cancelled()
    {
        using var scope = new TestFileSystemScope();
        var otherPath = SaveSampleProject(scope, "other.annotator.json", "otherClass");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Save };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService
            {
                SaveProjectPath = () => null,
                LoadProjectPath = otherPath,
            },
            ui);
        vm.AddClassCommand.Execute(null);

        await vm.LoadProjectCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.True(vm.IsDirty);
        Assert.Single(vm.Classes);
        Assert.Equal("class0", vm.Classes[0].Name);
        Assert.Null(vm.ProjectFilePath);
    }

    [AvaloniaFact]
    public async Task ConfirmDiscardOrSaveAsync_skips_prompt_when_project_is_clean()
    {
        using var scope = new TestFileSystemScope();
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Cancel };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService(), ui);

        var allowed = await vm.ConfirmDiscardOrSaveAsync("Unsaved changes");

        Assert.True(allowed);
        Assert.Equal(0, ui.ConfirmUnsavedChangesCallCount);
    }

    [AvaloniaFact]
    public async Task MainWindow_closing_cancels_when_dirty_and_closes_when_discarded_or_saved()
    {
        using var scope = new TestFileSystemScope();
        var savePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "on-close.annotator.json");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Cancel };
        var dialogs = new StubFileDialogService { SaveProjectPath = () => savePath };
        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        var closed = false;
        var closedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) =>
        {
            closed = true;
            closedTcs.TrySetResult();
        };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        vm.AttachServices(dialogs, ui);
        vm.AddClassCommand.Execute(null);
        Assert.True(vm.IsDirty);

        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.Equal("Unsaved changes", ui.LastUnsavedChangesTitle);

        ui.UnsavedChangesResult = UnsavedChangesChoice.Save;
        window.Close();
        await closedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Dispatcher.UIThread.RunJobs();

        Assert.True(closed);
        Assert.Equal(2, ui.ConfirmUnsavedChangesCallCount);
        Assert.False(vm.IsDirty);
        Assert.True(scope.FileSystem.File.Exists(savePath));
    }

    [AvaloniaFact]
    public async Task Import_yolo_when_dirty_aborts_on_cancel()
    {
        using var scope = new TestFileSystemScope();
        var yamlPath = SaveSampleYoloDataset(scope, "importedClass");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Cancel };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yamlPath }, ui);
        vm.AddClassCommand.Execute(null);

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.Equal("Import YOLO dataset", ui.LastUnsavedChangesTitle);
        Assert.True(vm.IsDirty);
        Assert.Single(vm.Classes);
        Assert.Equal("class0", vm.Classes[0].Name);
        Assert.Empty(vm.ImageRows);
    }

    [AvaloniaFact]
    public async Task Import_yolo_when_dirty_imports_on_discard()
    {
        using var scope = new TestFileSystemScope();
        var yamlPath = SaveSampleYoloDataset(scope, "importedClass");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Discard };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yamlPath }, ui);
        vm.ProjectFilePath = "/kept/original.annotator.json";
        vm.AddClassCommand.Execute(null);

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.True(vm.IsDirty);
        Assert.Single(vm.Classes);
        Assert.Equal("importedClass", vm.Classes[0].Name);
        Assert.Single(vm.ImageRows);
        Assert.Null(vm.ProjectFilePath);
    }

    [AvaloniaFact]
    public async Task Import_yolo_when_dirty_saves_before_importing_on_save()
    {
        using var scope = new TestFileSystemScope();
        var currentSavePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "current.annotator.json");
        var yamlPath = SaveSampleYoloDataset(scope, "importedClass");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Save };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService
            {
                SaveProjectPath = () => currentSavePath,
                DataYamlPath = yamlPath,
            },
            ui);
        vm.AddClassCommand.Execute(null);

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.True(scope.FileSystem.File.Exists(currentSavePath));
        var (savedCurrent, _) = ProjectStore.Load(scope.FileSystem, currentSavePath);
        Assert.Single(savedCurrent.Classes);
        Assert.Equal("class0", savedCurrent.Classes[0].Name);

        Assert.Single(vm.Classes);
        Assert.Equal("importedClass", vm.Classes[0].Name);
        Assert.Single(vm.ImageRows);
        Assert.Null(vm.ProjectFilePath);
    }

    [AvaloniaFact]
    public async Task Import_yolo_when_dirty_aborts_when_save_is_cancelled()
    {
        using var scope = new TestFileSystemScope();
        var yamlPath = SaveSampleYoloDataset(scope, "importedClass");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Save };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService
            {
                SaveProjectPath = () => null,
                DataYamlPath = yamlPath,
            },
            ui);
        vm.AddClassCommand.Execute(null);

        await vm.ImportYoloCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.True(vm.IsDirty);
        Assert.Single(vm.Classes);
        Assert.Equal("class0", vm.Classes[0].Name);
        Assert.Empty(vm.ImageRows);
    }

    [AvaloniaFact]
    public async Task Import_yolo_when_clean_skips_prompt()
    {
        using var scope = new TestFileSystemScope();
        var yamlPath = SaveSampleYoloDataset(scope, "importedClass");
        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Cancel };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yamlPath }, ui);

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(0, ui.ConfirmUnsavedChangesCallCount);
        Assert.Single(vm.Classes);
        Assert.Equal("importedClass", vm.Classes[0].Name);
        Assert.Single(vm.ImageRows);
    }

    private static string SaveSampleProject(TestFileSystemScope scope, string fileName, string className)
    {
        var fs = scope.FileSystem;
        var imgPath = InMemoryFileSystem.PreparePath(fs, "imgs", $"{className}.png");
        fs.File.WriteAllBytes(imgPath, TinyPng);
        var projectPath = InMemoryFileSystem.PreparePath(fs, fileName);
        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = className, ColorArgb = "#FF4FC3F7" } },
            Images = { new ImageItem { AbsolutePath = imgPath } },
        };
        ProjectStore.Save(fs, project, projectPath);
        return projectPath;
    }

    private static string SaveSampleYoloDataset(TestFileSystemScope scope, string className)
    {
        var fs = scope.FileSystem;
        var imgPath = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", $"{className}.png");
        fs.File.WriteAllBytes(imgPath, TinyPng);
        var labelPath = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", $"{className}.txt");
        fs.File.WriteAllText(labelPath, "0 0.5 0.5 0.4 0.4\n");
        var yamlPath = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yamlPath, $"path: .\ntrain: images/train\nnames:\n  - {className}\n");
        return yamlPath;
    }
}
