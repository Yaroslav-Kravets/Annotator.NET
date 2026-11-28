// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

public static class ManualContent
{
    public static string Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "USER_MANUAL.md");
        return File.Exists(path) ? File.ReadAllText(path) : "User manual file was not found.";
    }
}
