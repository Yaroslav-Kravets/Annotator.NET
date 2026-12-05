// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Models;

using System.Text.Json.Serialization;

public sealed class ImageItem
{
    public string AbsolutePath { get; set; } = string.Empty;

    public List<Annotation> Annotations { get; set; } = new();

    [JsonIgnore]
    public string FileName => Path.GetFileName(this.AbsolutePath);
}
