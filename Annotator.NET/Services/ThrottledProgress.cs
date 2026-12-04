// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

internal sealed class ThrottledProgress : IProgress<OperationProgress>
{
    private const long MinIntervalMs = 50;

    private readonly IProgress<OperationProgress> inner;
    private long lastReportTick;

    public ThrottledProgress(IProgress<OperationProgress> inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        this.inner = inner;
    }

    public void Report(OperationProgress value)
    {
        var now = Environment.TickCount64;
        var isBoundary = value.Completed <= 1 || (value.Total > 0 && value.Completed >= value.Total);
        if (!isBoundary && now - Volatile.Read(ref this.lastReportTick) < MinIntervalMs)
        {
            return;
        }

        Volatile.Write(ref this.lastReportTick, now);
        this.inner.Report(value);
    }
}
