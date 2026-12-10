// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions;
using Microsoft.Win32.SafeHandles;

internal sealed class HookedFileStreamFactory : IFileStreamFactory
{
    private readonly IFileStreamFactory inner;
    private readonly Action<string> onNew;

    public HookedFileStreamFactory(IFileStreamFactory inner, Action<string> onNew)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(onNew);
        this.inner = inner;
        this.onNew = onNew;
    }

    public IFileSystem FileSystem => this.inner.FileSystem;

    public FileSystemStream New(SafeFileHandle handle, FileAccess access)
        => this.inner.New(handle, access);

    public FileSystemStream New(SafeFileHandle handle, FileAccess access, int bufferSize)
        => this.inner.New(handle, access, bufferSize);

    public FileSystemStream New(SafeFileHandle handle, FileAccess access, int bufferSize, bool isAsync)
        => this.inner.New(handle, access, bufferSize, isAsync);

    public FileSystemStream New(string path, FileMode mode)
    {
        this.onNew(path);
        return this.inner.New(path, mode);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access)
    {
        this.onNew(path);
        return this.inner.New(path, mode, access);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share)
    {
        this.onNew(path);
        return this.inner.New(path, mode, access, share);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize)
    {
        this.onNew(path);
        return this.inner.New(path, mode, access, share, bufferSize);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize, bool useAsync)
    {
        this.onNew(path);
        return this.inner.New(path, mode, access, share, bufferSize, useAsync);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize, FileOptions options)
    {
        this.onNew(path);
        return this.inner.New(path, mode, access, share, bufferSize, options);
    }

    public FileSystemStream New(string path, FileStreamOptions options)
    {
        this.onNew(path);
        return this.inner.New(path, options);
    }

    public FileSystemStream Wrap(FileStream fileStream)
        => this.inner.Wrap(fileStream);
}
