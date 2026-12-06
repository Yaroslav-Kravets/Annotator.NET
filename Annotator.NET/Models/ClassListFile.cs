// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Models;

using System.Text.Json.Serialization;

public sealed class ClassListFile
{
    [JsonRequired]
    public int Version { get; set; } = 1;

    [JsonRequired]
    public List<LabelClass> Classes { get; set; } = new();
}
