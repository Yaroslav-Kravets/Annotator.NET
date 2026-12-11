// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Services;
using Xunit;

public class ImageFileScannerTests
{
    [Fact]
    public void FromFolder_returns_supported_images_in_deterministic_order()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var folder = InMemoryFileSystem.PreparePath(fs, "images");
        fs.Directory.CreateDirectory(folder);

        fs.File.WriteAllText(fs.Path.Combine(folder, "c.png"), string.Empty);
        fs.File.WriteAllText(fs.Path.Combine(folder, "B.jpg"), string.Empty);
        fs.File.WriteAllText(fs.Path.Combine(folder, "a.jpg"), string.Empty);
        fs.File.WriteAllText(fs.Path.Combine(folder, "A.jpg"), string.Empty);
        fs.File.WriteAllText(fs.Path.Combine(folder, "notes.txt"), string.Empty);

        var actual = ImageFileScanner.FromFolder(fs, folder)
            .Select(p => fs.Path.GetFileName(p))
            .ToList();

        Assert.Equal(["A.jpg", "a.jpg", "B.jpg", "c.png"], actual);
    }

    [Fact]
    public void FromFolder_returns_empty_when_folder_does_not_exist()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var missing = InMemoryFileSystem.PreparePath(fs, "missing");

        var actual = ImageFileScanner.FromFolder(fs, missing).ToList();

        Assert.Empty(actual);
    }
}
