namespace Annotator.NET.Models;

public sealed class ClassListFile
{
    public int Version { get; set; } = 1;
    public List<LabelClass> Classes { get; set; } = new();
}
