namespace Annotator.NET.Models;

public sealed class ImageItem
{
    public string AbsolutePath { get; set; } = string.Empty;
    public DatasetSplit Split { get; set; } = DatasetSplit.Train;
    public List<Annotation> Annotations { get; set; } = new();

    public string FileName => Path.GetFileName(AbsolutePath);
}
