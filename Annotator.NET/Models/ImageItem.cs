// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Models;

using System.Text.Json.Serialization;

public sealed class ImageItem
{
    [JsonRequired]
    public string AbsolutePath { get; set; } = string.Empty;

    [JsonRequired]
    public List<Annotation> Annotations { get; set; } = new();

    [JsonIgnore]
    public string FileName => Path.GetFileName(this.AbsolutePath);
}
