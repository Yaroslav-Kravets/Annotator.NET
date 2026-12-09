// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Text;

internal sealed class HookedFile : MockFile
{
    private readonly IFile inner;
    private readonly Action<string>? onRead;
    private readonly Action<string>? onWrite;
    private readonly Action<string, string>? onCopy;
    private readonly Action<string, string>? onMove;
    private readonly Action<string>? onExists;

    public HookedFile(
        MockFileSystem fileSystem,
        Action<string>? onRead = null,
        Action<string>? onWrite = null,
        Action<string, string>? onCopy = null,
        Action<string, string>? onMove = null,
        Action<string>? onExists = null)
        : base(RequireFileSystem(fileSystem))
    {
        this.inner = fileSystem.File;
        this.onRead = onRead;
        this.onWrite = onWrite;
        this.onCopy = onCopy;
        this.onMove = onMove;
        this.onExists = onExists;
    }

    public override string ReadAllText(string path)
    {
        this.onRead?.Invoke(path);
        return this.inner.ReadAllText(path);
    }

    public override string ReadAllText(string path, Encoding encoding)
    {
        this.onRead?.Invoke(path);
        return this.inner.ReadAllText(path, encoding);
    }

    public override string[] ReadAllLines(string path)
    {
        this.onRead?.Invoke(path);
        return this.inner.ReadAllLines(path);
    }

    public override string[] ReadAllLines(string path, Encoding encoding)
    {
        this.onRead?.Invoke(path);
        return this.inner.ReadAllLines(path, encoding);
    }

    public override void WriteAllText(string path, string? contents)
    {
        this.onWrite?.Invoke(path);
        this.inner.WriteAllText(path, contents);
    }

    public override void WriteAllText(string path, string? contents, Encoding encoding)
    {
        this.onWrite?.Invoke(path);
        this.inner.WriteAllText(path, contents, encoding);
    }

    public override void Copy(string sourceFileName, string destFileName)
    {
        this.onCopy?.Invoke(sourceFileName, destFileName);
        this.inner.Copy(sourceFileName, destFileName);
    }

    public override void Copy(string sourceFileName, string destFileName, bool overwrite)
    {
        this.onCopy?.Invoke(sourceFileName, destFileName);
        this.inner.Copy(sourceFileName, destFileName, overwrite);
    }

    public override void Move(string sourceFileName, string destFileName)
    {
        this.onMove?.Invoke(sourceFileName, destFileName);
        this.inner.Move(sourceFileName, destFileName);
    }

    public override void Move(string sourceFileName, string destFileName, bool overwrite)
    {
        this.onMove?.Invoke(sourceFileName, destFileName);
        this.inner.Move(sourceFileName, destFileName, overwrite);
    }

    public override bool Exists(string? path)
    {
        if (path is not null)
        {
            this.onExists?.Invoke(path);
        }

        return this.inner.Exists(path);
    }

    private static MockFileSystem RequireFileSystem(MockFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        return fileSystem;
    }
}
