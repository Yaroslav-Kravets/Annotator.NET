// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using System.Reflection;
using System.Runtime.ExceptionServices;

[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy generates a runtime subtype.")]
internal class HookedFile : DispatchProxy
{
    private IFile inner = null!;
    private Action<string>? onRead;
    private Action<string>? onWrite;
    private Action<string, string>? onCopy;
    private Action<string, string>? onMove;
    private Action<string>? onExists;

    public static IFile Create(
        IFile inner,
        Action<string>? onRead = null,
        Action<string>? onWrite = null,
        Action<string, string>? onCopy = null,
        Action<string, string>? onMove = null,
        Action<string>? onExists = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        var proxy = Create<IFile, HookedFile>();
        var instance = (HookedFile)(object)proxy;
        instance.inner = inner;
        instance.onRead = onRead;
        instance.onWrite = onWrite;
        instance.onCopy = onCopy;
        instance.onMove = onMove;
        instance.onExists = onExists;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        if (targetMethod.Name is nameof(IFile.ReadAllText) or nameof(IFile.ReadAllLines) && args is [string readPath, ..])
        {
            this.onRead?.Invoke(readPath);
        }
        else if (targetMethod.Name == nameof(IFile.WriteAllText) && args is [string writePath, ..])
        {
            this.onWrite?.Invoke(writePath);
        }
        else if (targetMethod.Name == nameof(IFile.Copy) && args is [string src, string dst, ..])
        {
            this.onCopy?.Invoke(src, dst);
        }
        else if (targetMethod.Name == nameof(IFile.Move) && args is [string moveSrc, string moveDst, ..])
        {
            this.onMove?.Invoke(moveSrc, moveDst);
        }
        else if (targetMethod.Name == nameof(IFile.Exists) && args is [string existsPath])
        {
            this.onExists?.Invoke(existsPath);
        }

        try
        {
            return targetMethod.Invoke(this.inner, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }
}
