// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

public readonly record struct OperationProgress(int Completed, int Total, string? Message = null)
{
    public double Percentage => this.Total > 0
        ? Math.Clamp((double)this.Completed * 100.0 / this.Total, 0.0, 100.0)
        : 0.0;
}
