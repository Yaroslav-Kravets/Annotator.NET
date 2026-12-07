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
        Action<string, string>? onCopy = null,
        Action<string>? onEnumerateFiles = null,
        Action<string>? onGetFullPath = null,
        Action<string, string>? onMove = null,
        Action<string>? onExists = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        this.inner = inner;
        this.File = HookedFile.Create(inner.File, onReadAllText, onWriteAllText, onCopy, onMove, onExists);
        this.Directory = onEnumerateFiles is null
            ? inner.Directory
            : HookedDirectory.Create(inner.Directory, onEnumerateFiles);
        this.Path = onGetFullPath is null
            ? inner.Path
            : HookedPath.Create(inner.Path, onGetFullPath);
    }

    public IFile File { get; }

    public IDirectory Directory { get; }

    public IFileInfoFactory FileInfo => this.inner.FileInfo;

    public IFileVersionInfoFactory FileVersionInfo => this.inner.FileVersionInfo;

    public IDirectoryInfoFactory DirectoryInfo => this.inner.DirectoryInfo;

    public IDriveInfoFactory DriveInfo => this.inner.DriveInfo;

    public IPath Path { get; }

    public IFileSystemWatcherFactory FileSystemWatcher => this.inner.FileSystemWatcher;

    public IFileStreamFactory FileStream => this.inner.FileStream;
}
