// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

public static class ImageFileScanner
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp",
    };

    public static IEnumerable<string> FromFolder(string folderPath)
    {
        if (!Directory.Exists(folderPath))
        {
            yield break;
        }

        foreach (var file in Directory.EnumerateFiles(folderPath))
        {
            if (Extensions.Contains(Path.GetExtension(file)))
            {
                yield return Path.GetFullPath(file);
            }
        }
    }

    public static IEnumerable<string> FromFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (!Extensions.Contains(Path.GetExtension(path)))
            {
                continue;
            }

            yield return Path.GetFullPath(path);
        }
    }
}
