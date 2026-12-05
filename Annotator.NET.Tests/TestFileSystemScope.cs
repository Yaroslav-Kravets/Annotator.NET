// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions.TestingHelpers;
using Annotator.NET.FileSystem.TestSupport;

public sealed class TestFileSystemScope : IDisposable
{
    public TestFileSystemScope()
    {
        this.FileSystem = InMemoryFileSystem.Create();
    }

    public MockFileSystem FileSystem { get; }

    public void Dispose()
    {
    }
}
