// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

public static class ManualContent
{
    private const string ResourceName = "Annotator.NET.Assets.USER_MANUAL.md";

    public static string Load()
    {
        using var stream = typeof(ManualContent).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return "User manual file was not found.";
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
