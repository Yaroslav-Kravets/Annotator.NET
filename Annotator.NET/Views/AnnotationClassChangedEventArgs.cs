using Annotator.NET.Models;

namespace Annotator.NET.Views;

public sealed class AnnotationClassChangedEventArgs(Annotation annotation, int newClassId) : EventArgs
{
    public Annotation Annotation { get; } = annotation;
    public int NewClassId { get; } = newClassId;
}