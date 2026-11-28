// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions.TestingHelpers;
using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Services;
using RealFileSystem = System.IO.Abstractions.FileSystem;

public sealed class AppIoTestScope : IDisposable
{
    private static readonly object Gate = new();

    public AppIoTestScope()
    {
        Monitor.Enter(Gate);
        this.FileSystem = InMemoryFileSystem.Create();
        AppIo.FileSystem = this.FileSystem;
    }

    public MockFileSystem FileSystem { get; }

    public void Dispose()
    {
        AppIo.FileSystem = new RealFileSystem();
        Monitor.Exit(Gate);
    }
}
