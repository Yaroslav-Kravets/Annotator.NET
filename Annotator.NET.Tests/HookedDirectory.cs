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
internal class HookedDirectory : DispatchProxy
{
    private IDirectory inner = null!;
    private Action<string>? onEnumerateFiles;

    public static IDirectory Create(
        IDirectory inner,
        Action<string>? onEnumerateFiles = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        var proxy = Create<IDirectory, HookedDirectory>();
        var instance = (HookedDirectory)(object)proxy;
        instance.inner = inner;
        instance.onEnumerateFiles = onEnumerateFiles;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        if (targetMethod.Name == nameof(IDirectory.EnumerateFiles) && args is [string path, ..])
        {
            this.onEnumerateFiles?.Invoke(path);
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
