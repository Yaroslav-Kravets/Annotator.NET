// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Models;

public sealed class LabelClass
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string ColorArgb { get; set; } = "#FF4FC3F7";
}
