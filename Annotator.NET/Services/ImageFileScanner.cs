// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.IO.Abstractions;

public static class ImageFileScanner
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp",
    };

    public static bool IsSupportedImagePath(IFileSystem fileSystem, string path)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(path);
        return Extensions.Contains(fileSystem.Path.GetExtension(path));
    }

    public static IEnumerable<string> FromFolder(
        IFileSystem fileSystem,
        string folderPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(folderPath);
        return EnumerateFolder(fileSystem, folderPath, cancellationToken);
    }

    public static IEnumerable<string> FromFiles(IFileSystem fileSystem, IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(paths);
        return EnumerateFiles(fileSystem, paths);
    }

    private static IEnumerable<string> EnumerateFolder(
        IFileSystem fileSystem,
        string folderPath,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!fileSystem.Directory.Exists(folderPath))
        {
            yield break;
        }

        var files = new List<string>();
        foreach (var file in fileSystem.Directory.EnumerateFiles(folderPath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Extensions.Contains(fileSystem.Path.GetExtension(file)))
            {
                files.Add(fileSystem.Path.GetFullPath(file));
            }
        }

        foreach (var file in files
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p, StringComparer.Ordinal))
        {
            yield return file;
        }
    }

    private static IEnumerable<string> EnumerateFiles(IFileSystem fileSystem, IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (!Extensions.Contains(fileSystem.Path.GetExtension(path)))
            {
                continue;
            }

            yield return fileSystem.Path.GetFullPath(path);
        }
    }
}
