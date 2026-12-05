// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.ViewModels;
using Annotator.NET.Views;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Xunit;

public class AsyncFileOperationsTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task ExportYoloAsync_runs_off_UI_thread_toggles_IsBusy_and_reports_progress()
    {
        using var scope = new TestFileSystemScope();
        var uiThreadId = Environment.CurrentManagedThreadId;
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "imgs", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "imgs", "b.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");

        var enteredCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCopy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var copyThreadIds = new List<int>();
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onCopy: (_, _) =>
            {
                lock (copyThreadIds)
                {
                    copyThreadIds.Add(Environment.CurrentManagedThreadId);
                }

                enteredCopy.TrySetResult();
                releaseCopy.Task.GetAwaiter().GetResult();
            });

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(hookedFileSystem);
        vm.AttachServices(new StubFileDialogService { ExportFolderPath = exportRoot }, ui);
        vm.AddImages([img1, img2]);
        await vm.WaitForImageLoadAsync();

        var sawBusyTrue = false;
        var sawProgressPositive = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsBusy) && vm.IsBusy)
            {
                sawBusyTrue = true;
            }
            else if (e.PropertyName == nameof(MainViewModel.BusyProgress) && vm.BusyProgress > 0)
            {
                sawProgressPositive = true;
            }
        };

        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(vm.IsBusy);
        Assert.False(vm.IsNotBusy);
        Assert.True(vm.CanCancelBusyOperation);
        Assert.False(vm.CanSwitchImage);
        Assert.False(vm.LoadProjectCommand.CanExecute(null));
        Assert.False(vm.ExportYoloCommand.CanExecute(null));

        releaseCopy.TrySetResult();
        await exportTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(sawBusyTrue);
        Assert.True(sawProgressPositive);
        Assert.False(vm.IsBusy);
        Assert.True(vm.IsNotBusy);
        Assert.False(vm.CanCancelBusyOperation);
        Assert.True(vm.CanSwitchImage);
        Assert.All(copyThreadIds, id => Assert.NotEqual(uiThreadId, id));
        Assert.Equal($"Exported YOLO dataset to {exportRoot}", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task ExportYoloAsync_cancellation_cleans_partial_output_without_error_dialog()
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

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(hookedFileSystem);
        vm.AttachServices(new StubFileDialogService { ExportFolderPath = exportRoot }, ui);
        vm.AddImages([img1, img2]);
        await vm.WaitForImageLoadAsync();

        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(vm.CancelBusyOperationCommand.CanExecute(null));
        vm.CancelBusyOperationCommand.Execute(null);
        releaseCopy.TrySetResult();
        await exportTask;

        Assert.False(vm.IsBusy);
        Assert.Equal(0, ui.ShowValidationCallCount);
        Assert.Equal("YOLO export cancelled", vm.StatusText);
        Assert.False(fs.Directory.Exists(fs.Path.Combine(exportRoot, "detect")));
        Assert.False(fs.Directory.Exists(fs.Path.Combine(exportRoot, "segment")));
    }

    [AvaloniaFact]
    public async Task SaveProjectAsync_and_LoadProjectAsync_run_off_UI_thread()
    {
        using var scope = new TestFileSystemScope();
        var uiThreadId = Environment.CurrentManagedThreadId;
        var fs = scope.FileSystem;
        var imgPath = InMemoryFileSystem.PreparePath(fs, "imgs", "item.png");
        fs.File.WriteAllBytes(imgPath, TinyPng);
        var projectPath = InMemoryFileSystem.PreparePath(fs, "sample.annotator.json");

        var writeThreadIds = new List<int>();
        var readThreadIds = new List<int>();
        var enteredWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onReadAllText: p =>
            {
                if (p.EndsWith(".annotator.json", StringComparison.Ordinal))
                {
                    lock (readThreadIds)
                    {
                        readThreadIds.Add(Environment.CurrentManagedThreadId);
                    }
                }
            },
            onWriteAllText: p =>
            {
                if (p.Contains("sample.annotator.json", StringComparison.Ordinal))
                {
                    lock (writeThreadIds)
                    {
                        writeThreadIds.Add(Environment.CurrentManagedThreadId);
                    }

                    enteredWrite.TrySetResult();
                    releaseWrite.Task.GetAwaiter().GetResult();
                }
            });

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(hookedFileSystem);
        vm.AttachServices(
            new StubFileDialogService
            {
                SaveProjectPath = () => projectPath,
                LoadProjectPath = projectPath,
            },
            ui);
        vm.AddImages([imgPath]);
        await vm.WaitForImageLoadAsync();

        var saveTask = vm.SaveProjectCommand.ExecuteAsync(null);
        await enteredWrite.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(vm.IsBusy);
        Assert.False(vm.CanCancelBusyOperation);
        releaseWrite.TrySetResult();
        await saveTask;

        Assert.False(vm.IsBusy);
        Assert.False(vm.IsDirty);
        Assert.Single(writeThreadIds);
        Assert.NotEqual(uiThreadId, writeThreadIds[0]);

        vm.AddClassCommand.Execute(null);
        vm.MarkProjectClean();
        await vm.LoadProjectCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.False(vm.IsBusy);
        Assert.Single(readThreadIds);
        Assert.NotEqual(uiThreadId, readThreadIds[0]);
        Assert.Single(vm.ImageRows);
    }

    [AvaloniaFact]
    public async Task ImportYoloAsync_cancellation_preserves_existing_project()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "b.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        fs.File.WriteAllText(InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "a.txt"), "0 0.5 0.5 0.2 0.2\n");
        fs.File.WriteAllText(InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "b.txt"), "0 0.5 0.5 0.2 0.2\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  - imported\n");

        var enteredRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFileSystem = new HookedFileSystem(
            fs,
            onReadAllText: _ =>
            {
                enteredRead.TrySetResult();
                releaseRead.Task.GetAwaiter().GetResult();
            });

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(hookedFileSystem);
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yaml }, ui);
        vm.AddClassCommand.Execute(null);
        Assert.Single(vm.Classes);
        Assert.Equal("class0", vm.Classes[0].Name);

        var importTask = vm.ImportYoloCommand.ExecuteAsync(null);
        await enteredRead.Task.WaitAsync(TimeSpan.FromSeconds(5));

        vm.CancelBusyOperationCommand.Execute(null);
        releaseRead.TrySetResult();
        await importTask;

        Assert.False(vm.IsBusy);
        Assert.Equal(0, ui.ShowValidationCallCount);
        Assert.Equal("YOLO import cancelled", vm.StatusText);
        Assert.Single(vm.Classes);
        Assert.Equal("class0", vm.Classes[0].Name);
        Assert.Empty(vm.ImageRows);
    }

    [AvaloniaFact]
    public async Task LoadCurrentImage_decodes_off_UI_thread_and_discards_stale_bitmap_on_fast_switch()
    {
        using var scope = new TestFileSystemScope();
        var uiThreadId = Environment.CurrentManagedThreadId;
        var fs = scope.FileSystem;
        var first = InMemoryFileSystem.PreparePath(fs, "imgs", "first.png");
        var second = InMemoryFileSystem.PreparePath(fs, "imgs", "second.png");
        var firstBytes = TinyPng.Concat(new byte[] { 1 }).ToArray();
        var secondBytes = TinyPng.Concat(new byte[] { 2 }).ToArray();
        fs.File.WriteAllBytes(first, firstBytes);
        fs.File.WriteAllBytes(second, secondBytes);

        var firstDecodeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstDecode = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstDecodeFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var decodeThreadIds = new List<int>();
        Bitmap? staleBitmap = null;
        Bitmap? secondBitmap = null;

        using var vm = new MainViewModel(scope.FileSystem);
        var defaultDecode = vm.DecodeBitmap;
        vm.DecodeBitmap = stream =>
        {
            lock (decodeThreadIds)
            {
                decodeThreadIds.Add(Environment.CurrentManagedThreadId);
            }

            using var probe = new MemoryStream();
            stream.CopyTo(probe);
            var bytes = probe.ToArray();
            var isFirst = bytes.AsSpan().SequenceEqual(firstBytes);
            probe.Position = 0;

            if (isFirst)
            {
                firstDecodeStarted.TrySetResult();
                releaseFirstDecode.Task.GetAwaiter().GetResult();
                try
                {
                    staleBitmap = defaultDecode(probe);
                    return staleBitmap;
                }
                finally
                {
                    firstDecodeFinished.TrySetResult();
                }
            }

            secondBitmap = defaultDecode(probe);
            return secondBitmap;
        };

        vm.AddImages([first, second]);
        await firstDecodeStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(vm.IsLoadingImage);
        Assert.True(vm.ShowProgressIndicator);
        Assert.True(vm.ShowIndeterminateProgress);

        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();

        Assert.Same(secondBitmap, vm.CurrentBitmap);
        Assert.False(vm.IsLoadingImage);
        Assert.False(vm.ShowProgressIndicator);
        Assert.Equal("2 / 2", vm.StatusText);

        releaseFirstDecode.TrySetResult();
        await firstDecodeFinished.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Dispatcher.UIThread.RunJobs();

        Assert.Same(secondBitmap, vm.CurrentBitmap);
        Assert.NotNull(staleBitmap);
        AssertDisposed(staleBitmap!);
        Assert.All(decodeThreadIds, id => Assert.NotEqual(uiThreadId, id));
    }

    [AvaloniaFact]
    public async Task Disposing_MainViewModel_mid_decode_disposes_late_bitmap()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var path = InMemoryFileSystem.PreparePath(fs, "imgs", "slow.png");
        fs.File.WriteAllBytes(path, TinyPng);

        var decodeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDecode = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var decodeFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Bitmap? lateBitmap = null;

        var vm = new MainViewModel(scope.FileSystem);
        var defaultDecode = vm.DecodeBitmap;
        vm.DecodeBitmap = stream =>
        {
            decodeStarted.TrySetResult();
            releaseDecode.Task.GetAwaiter().GetResult();
            try
            {
                lateBitmap = defaultDecode(stream);
                return lateBitmap;
            }
            finally
            {
                decodeFinished.TrySetResult();
            }
        };

        vm.AddImages([path]);
        await decodeStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        vm.Dispose();

        releaseDecode.TrySetResult();
        await decodeFinished.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await vm.WaitForImageLoadAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.Null(vm.CurrentBitmap);
        Assert.NotNull(lateBitmap);
        AssertDisposed(lateBitmap!);
    }

    [AvaloniaFact]
    public async Task MainWindow_shows_progress_bar_and_cancel_button_while_busy()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(img, TinyPng);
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
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService { ExportFolderPath = exportRoot },
            new StubUserInteractionService());
        vm.AddImages([img]);
        await vm.WaitForImageLoadAsync();
        Dispatcher.UIThread.RunJobs();

        var progressBar = window.FindControl<ProgressBar>("BusyProgressBar");
        var cancelButton = window.FindControl<Button>("CancelOperationButton");
        Assert.NotNull(progressBar);
        Assert.NotNull(cancelButton);
        Assert.False(progressBar!.IsVisible);
        Assert.False(cancelButton!.IsVisible);

        var exportTask = vm.ExportYoloCommand.ExecuteAsync(null);
        await enteredCopy.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Dispatcher.UIThread.RunJobs();

        Assert.True(progressBar.IsVisible);
        Assert.True(cancelButton.IsVisible);

        releaseCopy.TrySetResult();
        await exportTask;
        Dispatcher.UIThread.RunJobs();

        Assert.False(progressBar.IsVisible);
        Assert.False(cancelButton.IsVisible);
        window.Close();
    }

    private static void AssertDisposed(Bitmap bitmap)
    {
        try
        {
            using var probe = new MemoryStream();
            bitmap.Save(probe);
            Assert.Fail("Expected disposed Bitmap.Save to fail.");
        }
        catch (Exception ex) when (ex is ObjectDisposedException or NullReferenceException)
        {
            // Avalonia clears PlatformImpl on Dispose(), causing Save() to throw NullReferenceException or ObjectDisposedException.
        }
    }
}
