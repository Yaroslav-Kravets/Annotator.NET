// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Models;

public sealed class AnnotationProject
{
    public int Version { get; set; } = 1;

    public List<LabelClass> Classes { get; set; } = new();

    public List<ImageItem> Images { get; set; } = new();
}
