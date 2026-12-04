// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions;

internal sealed class HookedFileSystem : IFileSystem
{
    private readonly IFileSystem inner;

    public HookedFileSystem(
        IFileSystem inner,
        Action<string>? onReadAllText = null,
        Action<string>? onWriteAllText = null,
        Action<string, string>? onCopy = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        this.inner = inner;
        this.File = HookedFile.Create(inner.File, onReadAllText, onWriteAllText, onCopy);
    }

    public IFile File { get; }

    public IDirectory Directory => this.inner.Directory;

    public IFileInfoFactory FileInfo => this.inner.FileInfo;

    public IFileVersionInfoFactory FileVersionInfo => this.inner.FileVersionInfo;

    public IDirectoryInfoFactory DirectoryInfo => this.inner.DirectoryInfo;

    public IDriveInfoFactory DriveInfo => this.inner.DriveInfo;

    public IPath Path => this.inner.Path;

    public IFileSystemWatcherFactory FileSystemWatcher => this.inner.FileSystemWatcher;

    public IFileStreamFactory FileStream => this.inner.FileStream;
}
