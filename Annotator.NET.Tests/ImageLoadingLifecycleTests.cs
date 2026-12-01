// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.ViewModels;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Xunit;

public class ImageLoadingLifecycleTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public void LoadCurrentImage_uses_AppIo_FileSystem_and_surfaces_warning_for_broken_images()
    {
        using var scope = new AppIoTestScope();
        var valid = InMemoryFileSystem.PreparePath(scope.FileSystem, "valid.png");
        var empty = InMemoryFileSystem.PreparePath(scope.FileSystem, "empty.png");
        var corrupt = InMemoryFileSystem.PreparePath(scope.FileSystem, "corrupt.png");
        var missing = InMemoryFileSystem.PreparePath(scope.FileSystem, "missing.png");
        scope.FileSystem.File.WriteAllBytes(valid, TinyPng);
        scope.FileSystem.File.WriteAllBytes(empty, Array.Empty<byte>());
        scope.FileSystem.File.WriteAllBytes(corrupt, "not-a-png"u8.ToArray());

        using var vm = new MainViewModel();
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

        Assert.NotNull(vm.CurrentBitmap);
        Assert.True(vm.HasCurrentImage);
        Assert.True(vm.CanUseDrawingTool);
        Assert.Equal("1 / 4", vm.StatusText);

        vm.SelectedRow = vm.ImageRows[1];
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.False(vm.CanUseDrawingTool);
        Assert.StartsWith("2 / 4 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("empty.png", vm.StatusText, StringComparison.Ordinal);

        vm.SelectedRow = vm.ImageRows[2];
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.StartsWith("3 / 4 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("corrupt.png", vm.StatusText, StringComparison.Ordinal);

        vm.SelectedRow = vm.ImageRows[3];
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.StartsWith("4 / 4 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("missing.png", vm.StatusText, StringComparison.Ordinal);

        vm.SelectedRow = vm.ImageRows[0];
        Assert.NotNull(vm.CurrentBitmap);
        Assert.True(vm.HasCurrentImage);
        Assert.Equal("1 / 4", vm.StatusText);
    }

    [AvaloniaFact]
    public void LoadCurrentImage_catches_IO_failures_on_locked_files()
    {
        using var scope = new AppIoTestScope();
        var valid = InMemoryFileSystem.PreparePath(scope.FileSystem, "valid.png");
        var locked = InMemoryFileSystem.PreparePath(scope.FileSystem, "locked.png");
        scope.FileSystem.File.WriteAllBytes(valid, TinyPng);
        scope.FileSystem.File.WriteAllBytes(locked, TinyPng);

        using var lockStream = scope.FileSystem.File.Open(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var vm = new MainViewModel();
        vm.AddImages([valid, locked]);

        vm.SelectedRow = vm.ImageRows[1];
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        Assert.StartsWith("2 / 2 — Warning:", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("locked.png", vm.StatusText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void Switching_and_Dispose_clear_CurrentBitmap_before_disposing_previous()
    {
        using var scope = new AppIoTestScope();
        var first = InMemoryFileSystem.PreparePath(scope.FileSystem, "first.png");
        var second = InMemoryFileSystem.PreparePath(scope.FileSystem, "second.png");
        scope.FileSystem.File.WriteAllBytes(first, TinyPng);
        scope.FileSystem.File.WriteAllBytes(second, TinyPng);

        using var vm = new MainViewModel();
        vm.AddImages([first, second]);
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

        var secondBitmap = vm.CurrentBitmap;
        Assert.NotNull(secondBitmap);

        vm.Dispose();
        vm.Dispose();
        Assert.Null(vm.CurrentBitmap);
        Assert.False(vm.HasCurrentImage);
        AssertDisposed(secondBitmap!);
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
