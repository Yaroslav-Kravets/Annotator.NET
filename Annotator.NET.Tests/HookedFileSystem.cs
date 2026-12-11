// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

internal sealed class HookedFileSystem : IFileSystem
{
    private readonly MockFileSystem inner;

    public HookedFileSystem(
        MockFileSystem inner,
        Action<string>? onReadAllText = null,
        Action<string>? onWriteAllText = null,
        Action<string, string>? onCopy = null,
        Action<string>? onEnumerateFiles = null,
        Action<string>? onGetFullPath = null,
        Action<string, string>? onMove = null,
        Action<string>? onExists = null,
        Action<string>? onFileStreamNew = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        this.inner = inner;
        var hasFileHooks = onReadAllText is not null
            || onWriteAllText is not null
            || onCopy is not null
            || onMove is not null
            || onExists is not null;
        this.File = hasFileHooks
            ? new HookedFile(inner, onReadAllText, onWriteAllText, onCopy, onMove, onExists)
            : inner.File;
        this.Directory = onEnumerateFiles is null
            ? inner.Directory
            : new HookedDirectory(inner, onEnumerateFiles);
        this.Path = onGetFullPath is null
            ? inner.Path
            : new HookedPath(inner, onGetFullPath);
        this.FileStream = onFileStreamNew is null
            ? inner.FileStream
            : new HookedFileStreamFactory(inner.FileStream, onFileStreamNew);
    }

    public IFile File { get; }

    public IDirectory Directory { get; }

    public IFileInfoFactory FileInfo => this.inner.FileInfo;

    public IFileVersionInfoFactory FileVersionInfo => this.inner.FileVersionInfo;

    public IDirectoryInfoFactory DirectoryInfo => this.inner.DirectoryInfo;

    public IDriveInfoFactory DriveInfo => this.inner.DriveInfo;

    public IPath Path { get; }

    public IFileSystemWatcherFactory FileSystemWatcher => this.inner.FileSystemWatcher;

    public IFileStreamFactory FileStream { get; }
}
