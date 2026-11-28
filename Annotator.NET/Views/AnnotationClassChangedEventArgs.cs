// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using Annotator.NET.Models;

public sealed class AnnotationClassChangedEventArgs(Annotation annotation, int newClassId) : EventArgs
{
    public Annotation Annotation { get; } = annotation;

    public int NewClassId { get; } = newClassId;
}
