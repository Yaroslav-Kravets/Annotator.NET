// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.Reflection;
using Avalonia.Platform.Storage;

public class RecordingStorageItem : DispatchProxy
{
    private Uri path = new("file:///tmp/item");
    private bool disposed;

    public static IStorageFile CreateFile(Uri path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var file = DispatchProxy.Create<IStorageFile, RecordingStorageItem>();
        ProxyOf(file).path = path;
        return file;
    }

    public static IStorageFolder CreateFolder(Uri path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var folder = DispatchProxy.Create<IStorageFolder, RecordingStorageItem>();
        ProxyOf(folder).path = path;
        return folder;
    }

    public static bool IsDisposed(IStorageItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return ProxyOf(item).disposed;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        return targetMethod.Name switch
        {
            "get_Path" => this.path,
            "get_Name" => "item",
            "get_CanBookmark" => false,
            "Dispose" => this.MarkDisposed(),
            _ => throw new NotSupportedException(targetMethod.Name),
        };
    }

    private static RecordingStorageItem ProxyOf(IStorageItem item) => (RecordingStorageItem)(object)item;

    private object? MarkDisposed()
    {
        this.disposed = true;
        return null;
    }
}
