// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

internal sealed class HookedDirectory : MockDirectory
{
    private readonly IDirectory inner;
    private readonly Action<string>? onEnumerateFiles;

    public HookedDirectory(
        MockFileSystem fileSystem,
        Action<string>? onEnumerateFiles = null)
        : base(RequireFileSystem(fileSystem), fileSystem.Directory.GetCurrentDirectory())
    {
        this.inner = fileSystem.Directory;
        this.onEnumerateFiles = onEnumerateFiles;
    }

    public override string GetCurrentDirectory() => this.inner.GetCurrentDirectory();

    public override void SetCurrentDirectory(string path) => this.inner.SetCurrentDirectory(path);

    public override IEnumerable<string> EnumerateFiles(string path)
    {
        this.onEnumerateFiles?.Invoke(path);
        return this.inner.EnumerateFiles(path);
    }

    public override IEnumerable<string> EnumerateFiles(string path, string searchPattern)
    {
        this.onEnumerateFiles?.Invoke(path);
        return this.inner.EnumerateFiles(path, searchPattern);
    }

    public override IEnumerable<string> EnumerateFiles(string path, string searchPattern, SearchOption searchOption)
    {
        this.onEnumerateFiles?.Invoke(path);
        return this.inner.EnumerateFiles(path, searchPattern, searchOption);
    }

    public override IEnumerable<string> EnumerateFiles(string path, string searchPattern, EnumerationOptions enumerationOptions)
    {
        this.onEnumerateFiles?.Invoke(path);
        return this.inner.EnumerateFiles(path, searchPattern, enumerationOptions);
    }

    private static MockFileSystem RequireFileSystem(MockFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        return fileSystem;
    }
}
