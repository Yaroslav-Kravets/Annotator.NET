// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Models;

public sealed class ImageItem
{
    public string AbsolutePath { get; set; } = string.Empty;

    public DatasetSplit Split { get; set; } = DatasetSplit.Train;

    public List<Annotation> Annotations { get; set; } = new();

    public string FileName => Path.GetFileName(this.AbsolutePath);
}
