// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.Security;
using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Models;
using Annotator.NET.ViewModels;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Xunit;

public class ImageLoadingLifecycleTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task LoadCurrentImage_uses_injected_FileSystem_and_surfaces_warning_for_broken_images()
    {
        using var scope = new TestFileSystemScope();
        var valid = InMemoryFileSystem.PreparePath(scope.FileSystem, "valid.png");
        var empty = InMemoryFileSystem.PreparePath(scope.FileSystem, "empty.png");
        var corrupt = InMemoryFileSystem.PreparePath(scope.FileSystem, "corrupt.png");
        var missing = InMemoryFileSystem.PreparePath(scope.FileSystem, "missing.png");
        scope.FileSystem.File.WriteAllBytes(valid, TinyPng);
        scope.FileSystem.File.WriteAllBytes(empty, Array.Empty<byte>());
        scope.FileSystem.File.WriteAllBytes(corrupt, "not-a-png"u8.ToArray());

        using var vm = new MainViewModel(scope.FileSystem);
        var defaultDecode = vm.DecodeBitmap;
        vm.DecodeBitmap = stream =>
        {
            using var probe = new MemoryStream();
            stream.CopyTo(probe);
            var bytes = probe.ToArray();
            if (!bytes.AsSpan().SequenceEqual(TinyPng))
            {
                throw new InvalidOperationException("Unable to load bitmap from provided data.");
            }

            probe.Position = 0;
            return defaultDecode(probe);
        };
        vm.AddImages([valid, empty, corrupt, missing]);
        await vm.WaitForImageLoadAsync();

        Assert.NotNull(vm.CurrentBitmap);
        Assert.True(vm.HasCurrentImage);
        Assert.True(vm.CanUseDrawingTool);
        Assert.Equal("1 / 4 — Added 4 images", vm.StatusText);

        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.False(vm.CanUseDrawingTool);
        Assert.StartsWith("2 / 4 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("empty.png", vm.StatusText, StringComparison.Ordinal);

        vm.SelectedRow = vm.ImageRows[2];
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.StartsWith("3 / 4 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("corrupt.png", vm.StatusText, StringComparison.Ordinal);

        vm.SelectedRow = vm.ImageRows[3];
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.StartsWith("4 / 4 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("missing.png", vm.StatusText, StringComparison.Ordinal);

        vm.SelectedRow = vm.ImageRows[0];
        await vm.WaitForImageLoadAsync();
        Assert.NotNull(vm.CurrentBitmap);
        Assert.True(vm.HasCurrentImage);
        Assert.Equal("1 / 4", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task LoadCurrentImage_catches_IO_failures_on_locked_files()
    {
        using var scope = new TestFileSystemScope();
        var valid = InMemoryFileSystem.PreparePath(scope.FileSystem, "valid.png");
        var locked = InMemoryFileSystem.PreparePath(scope.FileSystem, "locked.png");
        scope.FileSystem.File.WriteAllBytes(valid, TinyPng);
        scope.FileSystem.File.WriteAllBytes(locked, TinyPng);

        using var lockStream = scope.FileSystem.File.Open(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([valid, locked]);
        await vm.WaitForImageLoadAsync();

        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.StartsWith("2 / 2 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("locked.png", vm.StatusText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task LoadCurrentImage_clears_spinner_when_decode_throws_unhandled_exception()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "bad-decode.png");
        scope.FileSystem.File.WriteAllBytes(path, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.DecodeBitmap = _ => throw new InvalidCastException("bad decode");
        vm.AddImages([path]);
        await vm.WaitForImageLoadAsync();

        Assert.False(vm.IsLoadingImage);
        Assert.False(vm.ShowProgressIndicator);
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.StartsWith("1 / 1 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("bad-decode.png", vm.StatusText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task LoadCurrentImage_catches_SecurityException_and_surfaces_warning()
    {
        using var scope = new TestFileSystemScope();
        var blocked = InMemoryFileSystem.PreparePath(scope.FileSystem, "blocked.png");
        scope.FileSystem.File.WriteAllBytes(blocked, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.DecodeBitmap = _ => throw new SecurityException("Security restriction");
        vm.AddImages([blocked]);
        await vm.WaitForImageLoadAsync();

        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.StartsWith("1 / 1 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("blocked.png", vm.StatusText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Switching_and_Dispose_clear_CurrentBitmap_before_disposing_previous()
    {
        using var scope = new TestFileSystemScope();
        var first = InMemoryFileSystem.PreparePath(scope.FileSystem, "first.png");
        var second = InMemoryFileSystem.PreparePath(scope.FileSystem, "second.png");
        scope.FileSystem.File.WriteAllBytes(first, TinyPng);
        scope.FileSystem.File.WriteAllBytes(second, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([first, second]);
        await vm.WaitForImageLoadAsync();
        var firstBitmap = vm.CurrentBitmap;
        Assert.NotNull(firstBitmap);

        var sawAliveDuringChanging = false;
        var sawNullOnChanged = false;
        vm.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentBitmap) && vm.CurrentBitmap == firstBitmap)
            {
                using var probe = new MemoryStream();
                firstBitmap!.Save(probe);
                sawAliveDuringChanging = true;
            }
        };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentBitmap) && vm.CurrentBitmap is null)
            {
                sawNullOnChanged = true;
            }
        };

        vm.SelectedRow = vm.ImageRows[1];

        Assert.True(sawAliveDuringChanging);
        Assert.True(sawNullOnChanged);
        AssertDisposed(firstBitmap!);

        await vm.WaitForImageLoadAsync();
        var secondBitmap = vm.CurrentBitmap;
        Assert.NotNull(secondBitmap);

        vm.Dispose();
        vm.Dispose();
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        AssertDisposed(secondBitmap!);
    }

    [AvaloniaFact]
    public async Task AddImages_with_empty_or_duplicate_paths_preserves_clean_state_and_status()
    {
        using var scope = new TestFileSystemScope();
        var valid = InMemoryFileSystem.PreparePath(scope.FileSystem, "valid.png");
        scope.FileSystem.File.WriteAllBytes(valid, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([]);

        Assert.Empty(vm.Classes);
        Assert.Empty(vm.ImageRows);
        Assert.False(vm.IsDirty);
        Assert.False(vm.UndoCommand.CanExecute(null));
        Assert.Equal("No new images", vm.StatusText);

        vm.AddImages([valid]);
        await vm.WaitForImageLoadAsync();
        Assert.Single(vm.ImageRows);
        Assert.Equal("1 / 1 — Added 1 image", vm.StatusText);
        vm.MarkProjectClean();

        vm.AddImages([valid]);
        Assert.Single(vm.ImageRows);
        Assert.False(vm.IsDirty);
        Assert.Equal("No new images", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task AddImages_respects_platform_path_case_sensitivity()
    {
        using var scope = new TestFileSystemScope();
        var lower = InMemoryFileSystem.PreparePath(scope.FileSystem, "frame.png");
        var upper = InMemoryFileSystem.PreparePath(scope.FileSystem, "FRAME.png");
        scope.FileSystem.File.WriteAllBytes(lower, TinyPng);
        scope.FileSystem.File.WriteAllBytes(upper, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([lower, upper]);
        await vm.WaitForImageLoadAsync();

        var expectedCount = OperatingSystem.IsWindows() ? 1 : 2;
        Assert.Equal(expectedCount, vm.ImageRows.Count);
    }

    [AvaloniaFact]
    public async Task ImageRowViewModel_caches_missing_state_and_refreshes_off_thread()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "item.png");
        scope.FileSystem.File.WriteAllBytes(path, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([path]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();
        var row = vm.ImageRows[0];

        Assert.False(row.Missing);
        Assert.Equal(string.Empty, row.StatusPrefix);
        Assert.Equal(0, row.AnnotationCount);

        var changedProps = new HashSet<string>();
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not null)
            {
                changedProps.Add(e.PropertyName);
            }
        };

        scope.FileSystem.File.Delete(path);
        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        });
        Assert.Equal(1, row.AnnotationCount);
        Assert.Contains(nameof(ImageRowViewModel.AnnotationCount), changedProps);
        Assert.False(row.Missing);
        Assert.DoesNotContain(nameof(ImageRowViewModel.Missing), changedProps);
        Assert.DoesNotContain(nameof(ImageRowViewModel.StatusPrefix), changedProps);

        changedProps.Clear();
        await vm.RefreshMissingAsync();

        Assert.True(row.Missing);
        Assert.Equal("!", row.StatusPrefix);
        Assert.Contains(nameof(ImageRowViewModel.Missing), changedProps);
        Assert.Contains(nameof(ImageRowViewModel.StatusPrefix), changedProps);
    }

    [AvaloniaFact]
    public async Task Failed_image_load_marks_selected_row_missing_and_recovery_clears_it()
    {
        using var scope = new TestFileSystemScope();
        var existingPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "ok.png");
        var missingPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "missing.png");
        scope.FileSystem.File.WriteAllBytes(existingPath, TinyPng);
        scope.FileSystem.File.WriteAllBytes(missingPath, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([existingPath, missingPath]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();

        scope.FileSystem.File.Delete(missingPath);
        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();

        Assert.True(vm.ImageRows[1].Missing);
        Assert.Equal("!", vm.ImageRows[1].StatusPrefix);

        scope.FileSystem.File.WriteAllBytes(missingPath, TinyPng);
        vm.SelectedRow = vm.ImageRows[0];
        await vm.WaitForImageLoadAsync();
        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();

        Assert.False(vm.ImageRows[1].Missing);
        Assert.Equal(string.Empty, vm.ImageRows[1].StatusPrefix);
    }

    [AvaloniaFact]
    public async Task LoadCurrentImage_refreshes_status_when_row_count_changes_during_load()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imageA = InMemoryFileSystem.PreparePath(fs, "A.png");
        var imageB = InMemoryFileSystem.PreparePath(fs, "B.png");
        var aBytes = TinyPng.Concat(new byte[] { 1 }).ToArray();
        var bBytes = TinyPng.Concat(new byte[] { 2 }).ToArray();
        fs.File.WriteAllBytes(imageA, aBytes);
        fs.File.WriteAllBytes(imageB, bBytes);

        var decodeAStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDecodeA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateDecodeA = false;

        using var vm = new MainViewModel(fs);
        var defaultDecode = vm.DecodeBitmap;
        vm.DecodeBitmap = stream =>
        {
            using var probe = new MemoryStream();
            stream.CopyTo(probe);
            var bytes = probe.ToArray();
            var isA = bytes.AsSpan().SequenceEqual(aBytes);
            probe.Position = 0;
            if (isA && gateDecodeA)
            {
                decodeAStarted.TrySetResult();
                releaseDecodeA.Task.GetAwaiter().GetResult();
            }

            return defaultDecode(probe);
        };

        vm.AddImages([imageA]);
        await vm.WaitForImageLoadAsync();
        vm.AddImages([imageB]);
        await vm.WaitForImageLoadAsync();

        gateDecodeA = true;
        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();
        vm.SelectedRow = vm.ImageRows[0];
        await decodeAStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(vm.IsLoadingImage);
        Assert.Equal("1 / 2 — Loading A.png...", vm.StatusText);

        vm.UndoCommand.Execute(null);

        Assert.Single(vm.ImageRows);
        Assert.Equal(imageA, vm.SelectedRow?.Item.AbsolutePath);
        Assert.Equal("1 / 1 — Loading A.png...", vm.StatusText);

        releaseDecodeA.TrySetResult();
        await vm.WaitForImageLoadAsync();

        Assert.False(vm.IsLoadingImage);
        Assert.NotNull(vm.CurrentBitmap);
        Assert.Equal("1 / 1", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Dispose_during_image_load_does_not_start_another_load()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "A.png");
        scope.FileSystem.File.WriteAllBytes(path, TinyPng);

        var decodeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDecode = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var vm = new MainViewModel(scope.FileSystem);
        var defaultDecode = vm.DecodeBitmap;
        vm.DecodeBitmap = stream =>
        {
            decodeStarted.TrySetResult();
            releaseDecode.Task.GetAwaiter().GetResult();
            return defaultDecode(stream);
        };

        vm.AddImages([path]);
        await decodeStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(vm.IsLoadingImage);

        var row = vm.ImageRows[0];
        var loadTask = vm.WaitForImageLoadAsync();
        vm.Dispose();
        releaseDecode.TrySetResult();
        await loadTask;

        Assert.False(vm.IsLoadingImage);
        Assert.Null(vm.CurrentBitmap);

        vm.SelectedRow = null;
        vm.SelectedRow = row;

        Assert.False(vm.IsLoadingImage);
        Assert.Null(vm.CurrentBitmap);
        Assert.Equal(row, vm.SelectedRow);
    }

    [AvaloniaFact]
    public async Task Clearing_project_cancels_in_flight_missing_check()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "A.png");
        scope.FileSystem.File.WriteAllBytes(path, TinyPng);

        var existsEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseExists = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockExists = false;
        var hooked = new HookedFileSystem(
            scope.FileSystem,
            onExists: _ =>
            {
                if (!blockExists)
                {
                    return;
                }

                blockExists = false;
                existsEntered.TrySetResult();
                releaseExists.Task.GetAwaiter().GetResult();
            });

        using var vm = new MainViewModel(hooked);
        vm.AddImages([path]);
        await vm.WaitForImageLoadAsync();
        await vm.WaitForMissingCheckAsync();

        var row = vm.ImageRows[0];
        Assert.False(row.Missing);

        scope.FileSystem.File.Delete(path);
        blockExists = true;
        var refresh = vm.RefreshMissingAsync();
        await existsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        vm.UndoCommand.Execute(null);
        Assert.Empty(vm.ImageRows);

        releaseExists.TrySetResult();
        await refresh;

        Assert.False(row.Missing);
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
