// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using Annotator.NET.Models;

public sealed class AnnotationClassChangedEventArgs : EventArgs
{
    public AnnotationClassChangedEventArgs(Annotation annotation, int newClassId)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        this.Annotation = annotation;
        this.NewClassId = newClassId;
    }

    public Annotation Annotation { get; }

    public int NewClassId { get; }
}
