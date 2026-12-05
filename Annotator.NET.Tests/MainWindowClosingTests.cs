// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.ViewModels;
using Annotator.NET.Views;
using Avalonia.Headless.XUnit;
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
            onWriteAllText: _ =>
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
}
