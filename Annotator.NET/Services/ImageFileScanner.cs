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

    public static bool IsSupportedImagePath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Extensions.Contains(AppIo.FileSystem.Path.GetExtension(path));
    }

    public static IEnumerable<string> FromFolder(
        string folderPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folderPath);
        return EnumerateFolder(folderPath, cancellationToken);
    }

    public static IEnumerable<string> FromFiles(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return EnumerateFiles(paths);
    }

    private static IEnumerable<string> EnumerateFolder(string folderPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fs = AppIo.FileSystem;
        if (!fs.Directory.Exists(folderPath))
        {
            yield break;
        }

        foreach (var file in fs.Directory.EnumerateFiles(folderPath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Extensions.Contains(fs.Path.GetExtension(file)))
            {
                yield return fs.Path.GetFullPath(file);
            }
        }
    }

    private static IEnumerable<string> EnumerateFiles(IEnumerable<string> paths)
    {
        var fs = AppIo.FileSystem;
        foreach (var path in paths)
        {
            if (!Extensions.Contains(fs.Path.GetExtension(path)))
            {
                continue;
            }

            yield return fs.Path.GetFullPath(path);
        }
    }
}
