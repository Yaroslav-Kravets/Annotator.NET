namespace Annotator.NET.Models;

public sealed class Annotation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int ClassId { get; set; }
    public AnnotationKind Kind { get; set; }
    public NormalizedBox? Box { get; set; }
    public List<double> PolygonPoints { get; set; } = new();
}
