// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.Security;
using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Models;
using Annotator.NET.Services;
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
        using var scope = new TestFileSystemScope();
        var badPath = InMemoryFileSystem.UnderRoot(scope.FileSystem, "project.json");
        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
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
        using var scope = new TestFileSystemScope();
        var badPath = InMemoryFileSystem.UnderRoot(scope.FileSystem, "classes.json");
        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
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
        using var scope = new TestFileSystemScope();
        var missingPath = InMemoryFileSystem.UnderRoot(scope.FileSystem, "missing.annotator.json");
        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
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
        using var scope = new TestFileSystemScope();
        var missingPath = InMemoryFileSystem.UnderRoot(scope.FileSystem, "missing.annotator-classes.json");
        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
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
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");
        var sourceImage = InMemoryFileSystem.PreparePath(fs, "out", "detect", "images", "train", "img.png");
        fs.File.WriteAllBytes(sourceImage, TinyPng);

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { ExportFolderPath = exportRoot }, ui);
        vm.AddImages([sourceImage]);
        await vm.WaitForImageLoadAsync();

        await vm.ExportYoloCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not export YOLO dataset", ui.LastTitle);
        Assert.Equal("YOLO export failed", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Export_yolo_with_missing_images_lists_them_and_aborts_when_user_cancels()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");
        var existingImage = InMemoryFileSystem.PreparePath(fs, "imgs", "present.png");
        var missingImage = InMemoryFileSystem.UnderRoot(fs, "imgs", "missing.png");
        fs.File.WriteAllBytes(existingImage, TinyPng);

        var ui = new StubUserInteractionService { ConfirmResult = false };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { ExportFolderPath = exportRoot }, ui);
        vm.AddImages([existingImage, missingImage]);
        await vm.WaitForImageLoadAsync();

        await vm.ExportYoloCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ConfirmWithListCallCount);
        Assert.Equal("Missing images — YOLO export", ui.LastConfirmTitle);
        Assert.NotNull(ui.LastConfirmItems);
        Assert.Equal(new[] { missingImage }, ui.LastConfirmItems);
        Assert.Equal("Continue without missing", ui.LastConfirmLabel);
        Assert.Equal("Cancel export", ui.LastCancelLabel);
        Assert.Equal(0, ui.ShowValidationCallCount);
        Assert.False(fs.Directory.Exists(exportRoot));
        Assert.Equal("YOLO export cancelled (1 missing)", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Export_yolo_with_missing_images_lists_them_and_exports_remaining_when_user_confirms()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");
        var existingImage = InMemoryFileSystem.PreparePath(fs, "imgs", "present.png");
        var missing1 = InMemoryFileSystem.UnderRoot(fs, "imgs", "gone1.png");
        var missing2 = InMemoryFileSystem.UnderRoot(fs, "imgs", "gone2.png");
        fs.File.WriteAllBytes(existingImage, TinyPng);

        var ui = new StubUserInteractionService { ConfirmResult = true };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { ExportFolderPath = exportRoot }, ui);
        vm.AddImages([existingImage, missing1, missing2]);
        await vm.WaitForImageLoadAsync();

        await vm.ExportYoloCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ConfirmWithListCallCount);
        Assert.NotNull(ui.LastConfirmItems);
        Assert.Equal(new[] { missing1, missing2 }, ui.LastConfirmItems);
        Assert.Equal(0, ui.ShowValidationCallCount);
        Assert.Single(fs.Directory.GetFiles(fs.Path.Combine(exportRoot, "detect", "images", "train")));
        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "detect", "images", "train", "present.png")));
        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "detect", "labels", "train", "present.txt")));
        Assert.Equal($"Exported YOLO dataset to {exportRoot} (skipped 2 missing)", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Save_project_as_prompts_even_when_clean_and_updates_project_path()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var initialPath = InMemoryFileSystem.PreparePath(fs, "initial.annotator.json");
        var copyPath = InMemoryFileSystem.PreparePath(fs, "copy.annotator.json");
        var promptCount = 0;
        var currentSaveTarget = initialPath;

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService
            {
                SaveProjectPath = () =>
                {
                    promptCount++;
                    return currentSaveTarget;
                },
            },
            ui);
        vm.AddClassCommand.Execute(null);
        await vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.False(vm.IsDirty);
        Assert.Equal(initialPath, vm.ProjectFilePath);
        Assert.Equal(1, promptCount);

        currentSaveTarget = copyPath;
        Assert.True(vm.SaveProjectAsCommand.CanExecute(null));
        await vm.SaveProjectAsCommand.ExecuteAsync(null);

        Assert.Equal(2, promptCount);
        Assert.True(fs.File.Exists(copyPath));
        Assert.Equal(copyPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);
        Assert.Equal($"Saved {copyPath}", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Save_project_as_preserves_existing_path_and_dirty_state_when_cancelled()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var initialPath = InMemoryFileSystem.PreparePath(fs, "initial.annotator.json");
        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { SaveProjectPath = () => null }, ui);
        vm.ProjectFilePath = initialPath;
        vm.AddClassCommand.Execute(null);
        Assert.True(vm.IsDirty);

        await vm.SaveProjectAsCommand.ExecuteAsync(null);

        Assert.Equal(initialPath, vm.ProjectFilePath);
        Assert.True(vm.IsDirty);
        Assert.False(fs.File.Exists(initialPath));
    }

    [AvaloniaFact]
    public async Task Export_yolo_into_folder_with_existing_export_shows_error_and_preserves_files()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");
        var existingExportFile = InMemoryFileSystem.PreparePath(fs, "out", "detect", "data.yaml");
        fs.File.WriteAllText(existingExportFile, "existing: true\n");
        var sourceImage = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(sourceImage, TinyPng);

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { ExportFolderPath = exportRoot }, ui);
        vm.AddImages([sourceImage]);
        await vm.WaitForImageLoadAsync();

        await vm.ExportYoloCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not export YOLO dataset", ui.LastTitle);
        Assert.Equal("YOLO export failed", vm.StatusText);
        Assert.Equal("existing: true\n", fs.File.ReadAllText(existingExportFile));
    }

    [AvaloniaTheory]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(IOException))]
    public async Task Open_folder_when_directory_enumeration_throws_shows_error_and_clears_busy(Type exceptionType)
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var folder = InMemoryFileSystem.PreparePath(fs, "restricted");
        fs.Directory.CreateDirectory(folder);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onEnumerateFiles: _ => throw CreateException(exceptionType, "Directory access denied"));

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(hookedFileSystem);
        vm.AttachServices(new StubFileDialogService { PickFolder = () => folder }, ui);

        await vm.OpenFolderCommand.ExecuteAsync(null);

        Assert.False(vm.IsBusy);
        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not open folder", ui.LastTitle);
        Assert.Equal("Open folder failed", vm.StatusText);
        Assert.Contains("Directory access denied", ui.LastValidationResult!.Errors);
        Assert.Empty(vm.ImageRows);
    }

    [AvaloniaFact]
    public async Task Open_files_when_picker_throws_shows_error_and_preserves_images()
    {
        using var scope = new TestFileSystemScope();
        var existing = InMemoryFileSystem.PreparePath(scope.FileSystem, "existing.png");
        scope.FileSystem.File.WriteAllBytes(existing, TinyPng);

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService { PickImageFiles = () => throw new UnauthorizedAccessException("File access denied") },
            ui);
        vm.AddImages([existing]);
        await vm.WaitForImageLoadAsync();

        await vm.OpenFilesCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not open files", ui.LastTitle);
        Assert.Equal("Open files failed", vm.StatusText);
        Assert.Contains("File access denied", ui.LastValidationResult!.Errors);
        Assert.Single(vm.ImageRows);
    }

    [AvaloniaTheory]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(NotSupportedException))]
    public async Task Open_files_with_invalid_path_shows_error_and_preserves_images(Type exceptionType)
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var existing = InMemoryFileSystem.PreparePath(fs, "existing.png");
        fs.File.WriteAllBytes(existing, TinyPng);

        var hookedFileSystem = new HookedFileSystem(
            fs,
            onGetFullPath: p =>
            {
                if (p.EndsWith("bad-path.png", StringComparison.Ordinal))
                {
                    throw CreateException(exceptionType, "Invalid image path");
                }
            });

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(hookedFileSystem);
        vm.AttachServices(
            new StubFileDialogService { PickImageFiles = () => new[] { "bad-path.png" } },
            ui);
        vm.AddImages([existing]);
        await vm.WaitForImageLoadAsync();

        await vm.OpenFilesCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not open files", ui.LastTitle);
        Assert.Equal("Open files failed", vm.StatusText);
        Assert.Contains("Invalid image path", ui.LastValidationResult!.Errors);
        Assert.Single(vm.ImageRows);
    }

    [AvaloniaFact]
    public async Task Open_files_when_cancelled_preserves_status_and_state()
    {
        using var scope = new TestFileSystemScope();
        var existing = InMemoryFileSystem.PreparePath(scope.FileSystem, "existing.png");
        scope.FileSystem.File.WriteAllBytes(existing, TinyPng);

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService { PickImageFiles = Array.Empty<string> },
            ui);
        vm.AddImages([existing]);
        await vm.WaitForImageLoadAsync();
        var statusBefore = vm.StatusText;

        await vm.OpenFilesCommand.ExecuteAsync(null);

        Assert.Equal(0, ui.ShowValidationCallCount);
        Assert.Equal(statusBefore, vm.StatusText);
        Assert.Single(vm.ImageRows);
    }

    [AvaloniaTheory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(SecurityException))]
    public async Task File_operation_catches_all_handled_file_exceptions(Type exceptionType)
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var projectPath = InMemoryFileSystem.PreparePath(fs, "sample.annotator.json");
        fs.File.WriteAllText(projectPath, "{}");
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onReadAllText: _ => throw CreateException(exceptionType, "Simulated failure"));

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(hookedFileSystem);
        vm.AttachServices(new StubFileDialogService { LoadProjectPath = projectPath }, ui);

        await vm.LoadProjectCommand.ExecuteAsync(null);

        Assert.False(vm.IsBusy);
        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not load project", ui.LastTitle);
        Assert.Equal("Load project failed", vm.StatusText);
        Assert.Contains("Simulated failure", ui.LastValidationResult!.Errors);
    }

    [AvaloniaFact]
    public async Task File_operation_does_not_swallow_non_file_exceptions()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var projectPath = InMemoryFileSystem.PreparePath(fs, "sample.annotator.json");
        fs.File.WriteAllText(projectPath, "{}");
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onReadAllText: _ => throw new InvalidCastException("Unexpected non-file bug"));

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(hookedFileSystem);
        vm.AttachServices(new StubFileDialogService { LoadProjectPath = projectPath }, ui);

        await Assert.ThrowsAsync<InvalidCastException>(() => vm.LoadProjectCommand.ExecuteAsync(null));

        Assert.False(vm.IsBusy);
        Assert.Equal(0, ui.ShowValidationCallCount);
    }

    [Fact]
    public void ProjectStore_save_writes_via_temp_file_in_same_directory_and_preserves_existing_file_on_write_failure()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var projectPath = InMemoryFileSystem.PreparePath(fs, "projects", "sample.annotator.json");
        const string originalJson = "{\"version\":1,\"classes\":[],\"images\":[]}";
        fs.File.WriteAllText(projectPath, originalJson);

        string? observedWritePath = null;
        string? observedMoveSrc = null;
        string? observedMoveDst = null;
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onFileStreamNew: p => observedWritePath = p,
            onMove: (src, dst) =>
            {
                observedMoveSrc = src;
                observedMoveDst = dst;
            });

        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "bee", ColorArgb = "#FF4FC3F7" }],
        };
        ProjectStore.Save(hookedFileSystem, project, projectPath);

        Assert.NotNull(observedWritePath);
        AssertShortAtomicTempName(observedWritePath, fs.Path.GetFileName(projectPath));
        Assert.NotEqual(projectPath, observedWritePath);
        Assert.Equal(fs.Path.GetDirectoryName(projectPath), fs.Path.GetDirectoryName(observedWritePath));
        Assert.Equal(observedWritePath, observedMoveSrc);
        Assert.Equal(projectPath, observedMoveDst);
        Assert.False(fs.File.Exists(observedWritePath));
        Assert.Single(fs.Directory.GetFiles(fs.Path.GetDirectoryName(projectPath)!));

        var savedBeforeFailure = fs.File.ReadAllText(projectPath);
        var failingFileSystem = new HookedFileSystem(
            fs,
            onFileStreamNew: p =>
            {
                fs.File.WriteAllText(p, "partial");
                throw new IOException("Disk full");
            });

        var ex = Assert.Throws<IOException>(() => ProjectStore.Save(failingFileSystem, new AnnotationProject(), projectPath));
        Assert.Equal("Disk full", ex.Message);
        Assert.Equal(savedBeforeFailure, fs.File.ReadAllText(projectPath));
        Assert.Single(fs.Directory.GetFiles(fs.Path.GetDirectoryName(projectPath)!));
    }

    [Fact]
    public void ClassStore_save_writes_via_temp_file_and_cleans_up_temp_file_on_move_failure()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var classesPath = InMemoryFileSystem.PreparePath(fs, "classes", "labels.annotator-classes.json");
        const string originalJson = "{\"classes\":[{\"id\":0,\"name\":\"existing\",\"colorArgb\":\"#FF4FC3F7\"}]}";
        fs.File.WriteAllText(classesPath, originalJson);

        string? observedWritePath = null;
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onFileStreamNew: p => observedWritePath = p,
            onMove: (_, _) => throw new IOException("Target locked"));

        var updated = new[] { new LabelClass { Id = 0, Name = "updated", ColorArgb = "#FF4FC3F7" } };
        var ex = Assert.Throws<IOException>(() => ClassStore.Save(hookedFileSystem, updated, classesPath));

        Assert.Equal("Target locked", ex.Message);
        Assert.NotNull(observedWritePath);
        AssertShortAtomicTempName(observedWritePath, fs.Path.GetFileName(classesPath));
        Assert.NotEqual(classesPath, observedWritePath);
        Assert.Equal(fs.Path.GetDirectoryName(classesPath), fs.Path.GetDirectoryName(observedWritePath));
        Assert.False(fs.File.Exists(observedWritePath));
        Assert.Equal(originalJson, fs.File.ReadAllText(classesPath));
        Assert.Single(fs.Directory.GetFiles(fs.Path.GetDirectoryName(classesPath)!));

        ClassStore.Save(fs, updated, classesPath);
        Assert.Contains("\"updated\"", fs.File.ReadAllText(classesPath), StringComparison.Ordinal);
        Assert.Single(fs.Directory.GetFiles(fs.Path.GetDirectoryName(classesPath)!));
    }

    [Fact]
    public void ProjectStore_save_cancellation_before_move_preserves_existing_file_and_cleans_temp()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var projectPath = InMemoryFileSystem.PreparePath(fs, "projects", "cancel.annotator.json");
        const string originalJson = "{\"version\":1,\"classes\":[],\"images\":[]}";
        fs.File.WriteAllText(projectPath, originalJson);

        using var cts = new CancellationTokenSource();
        string? observedWritePath = null;
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onFileStreamNew: p =>
            {
                observedWritePath = p;
                cts.Cancel();
            });

        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cancelled", ColorArgb = "#FF4FC3F7" }],
        };

        Assert.Throws<OperationCanceledException>(() => ProjectStore.Save(hookedFileSystem, project, projectPath, cts.Token));
        Assert.NotNull(observedWritePath);
        AssertShortAtomicTempName(observedWritePath, fs.Path.GetFileName(projectPath));
        Assert.False(fs.File.Exists(observedWritePath));
        Assert.Equal(originalJson, fs.File.ReadAllText(projectPath));
        Assert.Single(fs.Directory.GetFiles(fs.Path.GetDirectoryName(projectPath)!));
    }

    [AvaloniaFact]
    public async Task Load_project_with_null_polygonPoints_on_box_shows_error_and_stops_loading()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "box.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var loadPath = InMemoryFileSystem.PreparePath(fs, "input.annotator.json");
        var escapedImagePath = imagePath.Replace("\\", "\\\\", StringComparison.Ordinal);
        var json = $$"""
            {
              "version": 1,
              "classes": [{ "id": 0, "name": "cat", "colorArgb": "#FF4FC3F7" }],
              "images": [
                {
                  "absolutePath": "{{escapedImagePath}}",
                  "annotations": [
                    {
                      "id": "11111111-1111-1111-1111-111111111111",
                      "classId": 0,
                      "kind": 0,
                      "box": { "x": 0.1, "y": 0.2, "width": 0.3, "height": 0.4 },
                      "polygonPoints": null
                    }
                  ]
                }
              ]
            }
            """;
        fs.File.WriteAllText(loadPath, json);

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { LoadProjectPath = loadPath }, ui);

        await vm.LoadProjectCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Could not load project", ui.LastTitle);
        Assert.Contains(
            ui.LastValidationResult!.Errors,
            e => e.Contains("missing polygonPoints array", StringComparison.Ordinal));
        Assert.Equal("Load project failed", vm.StatusText);
        Assert.Empty(vm.ImageRows);
    }

    private static void AssertShortAtomicTempName(string tempPath, string targetFileName)
    {
        var tempName = Path.GetFileName(tempPath);
        Assert.Matches(@"^\.annotator\.[0-9a-f]{32}\.tmp$", tempName);
        Assert.DoesNotContain(targetFileName, tempName, StringComparison.Ordinal);
    }

    private static Exception CreateException(Type exceptionType, string message) =>
        exceptionType switch
        {
            _ when exceptionType == typeof(IOException) => new IOException(message),
            _ when exceptionType == typeof(UnauthorizedAccessException) => new UnauthorizedAccessException(message),
            _ when exceptionType == typeof(InvalidOperationException) => new InvalidOperationException(message),
            _ when exceptionType == typeof(ArgumentException) => new ArgumentException(message),
            _ when exceptionType == typeof(NotSupportedException) => new NotSupportedException(message),
            _ when exceptionType == typeof(InvalidDataException) => new InvalidDataException(message),
            _ when exceptionType == typeof(SecurityException) => new SecurityException(message),
            _ => throw new ArgumentOutOfRangeException(nameof(exceptionType), exceptionType, "Unsupported exception type."),
        };
}
