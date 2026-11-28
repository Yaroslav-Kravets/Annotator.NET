using Annotator.NET.Models;

namespace Annotator.NET.ViewModels;

public sealed class ImageRowViewModel
{
    public ImageItem Item { get; }
    public ImageRowViewModel(ImageItem item) => Item = item;

    public string Display => Item.FileName;
    public string Split => Item.Split.ToString();
    public int AnnotationCount => Item.Annotations.Count;
    public bool Missing => !File.Exists(Item.AbsolutePath);
    public string StatusPrefix => Missing ? "!" : Split[0].ToString();
}
