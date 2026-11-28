// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.IO.Abstractions;

internal static class AppIo
{
    public static IFileSystem FileSystem { get; set; } = new System.IO.Abstractions.FileSystem();
}
