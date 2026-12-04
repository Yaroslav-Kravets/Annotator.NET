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
internal class HookedPath : DispatchProxy
{
    private IPath inner = null!;
    private Action<string>? onGetFullPath;

    public static IPath Create(
        IPath inner,
        Action<string>? onGetFullPath = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        var proxy = Create<IPath, HookedPath>();
        var instance = (HookedPath)(object)proxy;
        instance.inner = inner;
        instance.onGetFullPath = onGetFullPath;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        if (targetMethod.Name == nameof(IPath.GetFullPath) && args is [string path, ..])
        {
            this.onGetFullPath?.Invoke(path);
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
