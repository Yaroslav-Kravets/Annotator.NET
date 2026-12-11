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
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Xunit;

public class MainWindowClosingTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task Closing_while_non_cancellable_operation_is_busy_cancels_close_and_sets_status()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var savePath = InMemoryFileSystem.PreparePath(fs, "saved.annotator.json");

        var enteredWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onFileStreamNew: _ =>
            {
                enteredWrite.TrySetResult();
                releaseWrite.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hookedFileSystem);
        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService { SaveProjectPath = () => savePath },
            new StubUserInteractionService());
        vm.AddClassCommand.Execute(null);

        var saveTask = vm.SaveProjectCommand.ExecuteAsync(null);
        await enteredWrite.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(vm.IsBusy);
        Assert.False(vm.CanCancelBusyOperation);

        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.True(window.IsVisible);
        Assert.Equal("Operation in progress…", vm.StatusText);

        releaseWrite.TrySetResult();
        await saveTask;
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True(closed);
    }

    [AvaloniaFact]
    public async Task Closing_while_cancellable_operation_is_busy_cancels_and_closes_when_finished()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "imgs", "b.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");

        var enteredCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onCopy: (_, _) =>
            {
                enteredCopy.TrySetResult();
                releaseCopy.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img1, img2]);
        await vm.WaitForImageLoadAsync();
        vm.MarkProjectClean();

        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot },
            new StubUserInteractionService());

        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(vm.IsBusy);
        Assert.True(vm.CanCancelBusyOperation);

        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.False(vm.CanCancelBusyOperation);
        Assert.Equal("Cancelling operation…", vm.StatusText);

        // A second close attempt while cancellation is unwinding keeps the cancelling status.
        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.Equal("Cancelling operation…", vm.StatusText);

        releaseCopy.TrySetResult();
        await exportTask;
        Dispatcher.UIThread.RunJobs();

        Assert.False(vm.IsBusy);
        Assert.True(closed);
    }

    [AvaloniaFact]
    public async Task Closing_during_export_cancel_that_ends_with_io_error_keeps_window_open()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "imgs", "b.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");

        var enteredCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onCopy: (_, _) =>
            {
                enteredCopy.TrySetResult();
                releaseCopy.Task.GetAwaiter().GetResult();
                throw new IOException("Simulated write failure after close request.");
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img1, img2]);
        await vm.WaitForImageLoadAsync();
        vm.MarkProjectClean();

        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var ui = new StubUserInteractionService();
        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot },
            ui);

        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        window.Close();
        Dispatcher.UIThread.RunJobs();

        releaseCopy.TrySetResult();
        await exportTask;
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.True(window.IsVisible);
        Assert.Equal("YOLO export failed", vm.StatusText);
        Assert.Equal(1, ui.ShowValidationCallCount);
    }

    [AvaloniaFact]
    public async Task Closing_mid_drag_cancels_drag_before_saving_unsaved_changes()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var savePath = InMemoryFileSystem.PreparePath(fs, "close-mid-drag.annotator.json");

        using var vm = new MainViewModel(fs);
        var window = new MainWindow { DataContext = vm };
        var closedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closedTcs.TrySetResult();
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService { SaveProjectPath = () => savePath },
            new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Save });
        vm.AddImages([img]);
        await vm.WaitForImageLoadAsync();

        var originalPoints = new List<double> { 0.2, 0.2, 0.6, 0.2, 0.4, 0.6 };
        var polygon = new Annotation
        {
            Kind = AnnotationKind.Polygon,
            PolygonPoints = new List<double>(originalPoints),
        };
        vm.CommitAnnotation(polygon);
        vm.CurrentTool = EditorTool.Select;
        vm.SelectAnnotation(polygon);
        Dispatcher.UIThread.RunJobs();

        var canvas = window.FindControl<AnnotationCanvas>("Canvas");
        Assert.NotNull(canvas);
        var side = Math.Min(canvas!.Bounds.Width, canvas.Bounds.Height);
        var imgX = (canvas.Bounds.Width - side) / 2;
        var imgY = (canvas.Bounds.Height - side) / 2;
        var vertexPt = canvas.TranslatePoint(new Point(imgX + (0.6 * side), imgY + (0.2 * side)), window)!.Value;
        var collapsePt = canvas.TranslatePoint(new Point(imgX + (0.2 * side), imgY + (0.2 * side)), window)!.Value;

        window.MouseDown(vertexPt, MouseButton.Left);
        window.MouseMove(collapsePt);
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasActiveDrag);
        Assert.True(YoloFormat.ComputePolygonArea(polygon.PolygonPoints) < YoloFormat.MinPolygonArea);

        window.Close();
        await closedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.HasActiveDrag);
        Assert.Equal(originalPoints, polygon.PolygonPoints);

        var (savedProject, _) = ProjectStore.Load(fs, savePath);
        Assert.Equal(originalPoints, savedProject.Images[0].Annotations[0].PolygonPoints);
    }

    [AvaloniaFact]
    public async Task Closing_dirty_project_while_cancellable_operation_is_busy_prompts_and_keeps_window_open_on_cancel()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "imgs", "b.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");

        var enteredCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onCopy: (_, _) =>
            {
                enteredCopy.TrySetResult();
                releaseCopy.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img1, img2]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();
        Assert.True(vm.IsDirty);

        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Cancel };
        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot },
            ui);

        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        window.Close();
        Dispatcher.UIThread.RunJobs();

        releaseCopy.TrySetResult();
        await exportTask;
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.True(window.IsVisible);
        Assert.True(vm.IsDirty);
        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.Equal("Unsaved changes", ui.LastUnsavedChangesTitle);
        Assert.Equal("YOLO export cancelled", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Closing_dirty_project_while_cancellable_operation_is_busy_prompts_and_saves_before_closing()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "imgs", "b.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");
        var savePath = InMemoryFileSystem.PreparePath(fs, "saved-after-cancel.annotator.json");

        var enteredCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onCopy: (_, _) =>
            {
                enteredCopy.TrySetResult();
                releaseCopy.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img1, img2]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();
        Assert.True(vm.IsDirty);

        var window = new MainWindow { DataContext = vm };
        var closedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closedTcs.TrySetResult();
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Save };
        vm.AttachServices(
            new StubFileDialogService
            {
                ExportFolderPath = exportRoot,
                SaveProjectPath = () => savePath,
            },
            ui);

        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        window.Close();
        Dispatcher.UIThread.RunJobs();

        releaseCopy.TrySetResult();
        await exportTask;
        await closedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Dispatcher.UIThread.RunJobs();

        Assert.False(vm.IsDirty);
        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
        Assert.True(fs.File.Exists(savePath));
    }

    [AvaloniaFact]
    public async Task Closing_dirty_project_while_cancellable_operation_is_busy_prompts_and_closes_on_discard()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "imgs", "b.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");

        var enteredCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onCopy: (_, _) =>
            {
                enteredCopy.TrySetResult();
                releaseCopy.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img1, img2]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();
        Assert.True(vm.IsDirty);

        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var ui = new StubUserInteractionService { UnsavedChangesResult = UnsavedChangesChoice.Discard };
        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot },
            ui);

        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        window.Close();
        Dispatcher.UIThread.RunJobs();

        releaseCopy.TrySetResult();
        await exportTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(closed);
        Assert.Equal(1, ui.ConfirmUnsavedChangesCallCount);
    }

    [AvaloniaFact]
    public async Task Closing_while_busy_that_completes_normally_before_cancel_keeps_window_open_and_resets_close_state()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var exportRoot1 = InMemoryFileSystem.UnderRoot(fs, "out1");
        var exportRoot2 = InMemoryFileSystem.UnderRoot(fs, "out2");

        var enteredFinalYaml = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFinalYaml = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredSecondCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecondCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var currentExport = 1;

        var hookedFileSystem = new HookedFileSystem(
            fs,
            onWriteAllText: path =>
            {
                if (Volatile.Read(ref currentExport) == 1
                    && path.Contains("segment", StringComparison.Ordinal)
                    && path.EndsWith("data.yaml", StringComparison.Ordinal))
                {
                    enteredFinalYaml.TrySetResult();
                    releaseFinalYaml.Task.GetAwaiter().GetResult();
                }
            },
            onCopy: (_, _) =>
            {
                if (Volatile.Read(ref currentExport) == 2)
                {
                    enteredSecondCopy.TrySetResult();
                    releaseSecondCopy.Task.GetAwaiter().GetResult();
                }
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();
        vm.MarkProjectClean();

        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var activeExportRoot = exportRoot1;
        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = activeExportRoot },
            new StubUserInteractionService());

        var export1 = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredFinalYaml.Task.WaitAsync(TimeSpan.FromSeconds(5));

        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(closed);
        Assert.Equal("Cancelling operation…", vm.StatusText);

        releaseFinalYaml.TrySetResult();
        await export1;
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.True(window.IsVisible);
        Assert.Equal($"Exported YOLO dataset to {exportRoot1}", vm.StatusText);

        Volatile.Write(ref currentExport, 2);
        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot2 },
            new StubUserInteractionService());

        var export2 = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredSecondCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(vm.CanCancelBusyOperation);
        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.False(vm.CanCancelBusyOperation);
        Assert.Equal("Cancelling operation…", vm.StatusText);

        releaseSecondCopy.TrySetResult();
        await export2;
        Dispatcher.UIThread.RunJobs();

        Assert.True(closed);
    }

    [AvaloniaFact]
    public async Task Closing_during_export_after_prior_io_error_still_cancels_and_closes()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "imgs", "b.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var exportRoot1 = InMemoryFileSystem.UnderRoot(fs, "out1");
        var exportRoot2 = InMemoryFileSystem.UnderRoot(fs, "out2");

        var enteredFirstCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredSecondCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecondCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempt = 1;

        var hookedFileSystem = new HookedFileSystem(
            fs,
            onCopy: (_, _) =>
            {
                if (Volatile.Read(ref attempt) == 1)
                {
                    enteredFirstCopy.TrySetResult();
                    releaseFirstCopy.Task.GetAwaiter().GetResult();
                    throw new IOException("Simulated write failure.");
                }

                enteredSecondCopy.TrySetResult();
                releaseSecondCopy.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img1, img2]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();
        vm.MarkProjectClean();

        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var ui = new StubUserInteractionService();
        vm.AttachServices(new StubFileDialogService { ExportFolderPath = exportRoot1 }, ui);

        var export1 = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredFirstCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));
        window.Close();
        Dispatcher.UIThread.RunJobs();
        releaseFirstCopy.TrySetResult();
        await export1;
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.Equal(1, ui.ShowValidationCallCount);

        Volatile.Write(ref attempt, 2);
        vm.AttachServices(new StubFileDialogService { ExportFolderPath = exportRoot2 }, ui);

        var export2 = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredSecondCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(closed);
        Assert.False(vm.CanCancelBusyOperation);
        Assert.Equal("Cancelling operation…", vm.StatusText);

        releaseSecondCopy.TrySetResult();
        await export2;
        Dispatcher.UIThread.RunJobs();

        Assert.True(closed);
    }

    [AvaloniaFact]
    public async Task Closing_during_export_missing_check_that_completes_before_cancel_does_not_leak_to_stage_two()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");

        var armedMissingHook = 0;
        var missingHookFired = 0;
        var enteredMissingCheck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseMissingCheck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredExportCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseExportCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var hookedFileSystem = new HookedFileSystem(
            fs,
            onExists: path =>
            {
                if (Volatile.Read(ref armedMissingHook) == 1
                    && string.Equals(path, img, StringComparison.Ordinal)
                    && Interlocked.Exchange(ref missingHookFired, 1) == 0)
                {
                    enteredMissingCheck.TrySetResult();
                    releaseMissingCheck.Task.GetAwaiter().GetResult();
                }
            },
            onCopy: (_, _) =>
            {
                enteredExportCopy.TrySetResult();
                releaseExportCopy.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();
        vm.MarkProjectClean();

        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot },
            new StubUserInteractionService());

        Volatile.Write(ref armedMissingHook, 1);
        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredMissingCheck.Task.WaitAsync(TimeSpan.FromSeconds(5));

        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(closed);

        // Release stage 1 before it observes cancellation; stage 2 then runs.
        releaseMissingCheck.TrySetResult();
        await enteredExportCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Clicking Cancel during stage 2 must cancel export without closing the window.
        Assert.True(vm.CancelBusyOperationCommand.CanExecute(null));
        vm.CancelBusyOperationCommand.Execute(null);
        releaseExportCopy.TrySetResult();
        await exportTask;
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.True(window.IsVisible);
        Assert.Equal("YOLO export cancelled", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Unhandled_exception_after_close_request_resets_pending_close_state()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var exportRoot1 = InMemoryFileSystem.UnderRoot(fs, "out1");
        var exportRoot2 = InMemoryFileSystem.UnderRoot(fs, "out2");

        var enteredFirstCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredSecondCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecondCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempt = 1;

        var hookedFileSystem = new HookedFileSystem(
            fs,
            onCopy: (_, _) =>
            {
                if (Volatile.Read(ref attempt) == 1)
                {
                    enteredFirstCopy.TrySetResult();
                    releaseFirstCopy.Task.GetAwaiter().GetResult();
                    throw new KeyNotFoundException("Simulated unhandled exception.");
                }

                enteredSecondCopy.TrySetResult();
                releaseSecondCopy.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();
        vm.MarkProjectClean();

        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot1 },
            new StubUserInteractionService());

        var export1 = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredFirstCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));
        window.Close();
        Dispatcher.UIThread.RunJobs();

        releaseFirstCopy.TrySetResult();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => export1);
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.False(vm.IsBusy);

        Volatile.Write(ref attempt, 2);
        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot2 },
            new StubUserInteractionService());

        var export2 = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredSecondCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        vm.CancelBusyOperationCommand.Execute(null);
        releaseSecondCopy.TrySetResult();
        await export2;
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.True(window.IsVisible);
        Assert.Equal("YOLO export cancelled", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Closing_while_toolbar_cancellation_is_unwinding_closes_when_cancelled()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "imgs", "b.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");

        var enteredCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onCopy: (_, _) =>
            {
                enteredCopy.TrySetResult();
                releaseCopy.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hookedFileSystem);
        vm.AddImages([img1, img2]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();
        vm.MarkProjectClean();

        var window = new MainWindow { DataContext = vm };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot },
            new StubUserInteractionService());

        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        vm.CancelBusyOperationCommand.Execute(null);
        Assert.True(vm.IsBusy);
        Assert.False(vm.CanCancelBusyOperation);

        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.Equal("Cancelling operation…", vm.StatusText);

        releaseCopy.TrySetResult();
        await exportTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(closed);
    }
}
