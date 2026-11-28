// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Models;

public sealed class Annotation
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public int ClassId { get; set; }

    public AnnotationKind Kind { get; set; }

    public NormalizedBox? Box { get; set; }

    public List<double> PolygonPoints { get; set; } = new();
}
