// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

internal sealed class HookedPath : MockPath
{
    private readonly IPath inner;
    private readonly Action<string>? onGetFullPath;

    public HookedPath(
        MockFileSystem fileSystem,
        Action<string>? onGetFullPath = null)
        : base(RequireFileSystem(fileSystem))
    {
        this.inner = fileSystem.Path;
        this.onGetFullPath = onGetFullPath;
    }

    public override string GetFullPath(string path)
    {
        this.onGetFullPath?.Invoke(path);
        return this.inner.GetFullPath(path);
    }

    public override string GetFullPath(string path, string basePath)
    {
        this.onGetFullPath?.Invoke(path);
        return this.inner.GetFullPath(path, basePath);
    }

    private static MockFileSystem RequireFileSystem(MockFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        return fileSystem;
    }
}
