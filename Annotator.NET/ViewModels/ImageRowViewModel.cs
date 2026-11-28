// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.ViewModels;

using Annotator.NET.Models;

public sealed class ImageRowViewModel
{
    public ImageRowViewModel(ImageItem item) => this.Item = item;

    public ImageItem Item { get; }

    public string Display => this.Item.FileName;

    public string Split => this.Item.Split.ToString();

    public int AnnotationCount => this.Item.Annotations.Count;

    public bool Missing => !File.Exists(this.Item.AbsolutePath);

    public string StatusPrefix => this.Missing ? "!" : this.Split[0].ToString();
}
