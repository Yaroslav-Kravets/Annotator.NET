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

    public static void WriteAllTextAtomic(
        string path,
        string content,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);

        cancellationToken.ThrowIfCancellationRequested();

        var fs = FileSystem;
        var directory = fs.Path.GetDirectoryName(path);
        var fileName = fs.Path.GetFileName(path);
        var tempName = $".{fileName}.{Guid.NewGuid():N}.tmp";
        var tempPath = string.IsNullOrEmpty(directory)
            ? tempName
            : fs.Path.Combine(directory, tempName);

        var moved = false;
        try
        {
            fs.File.WriteAllText(tempPath, content);
            cancellationToken.ThrowIfCancellationRequested();
            fs.File.Move(tempPath, path, overwrite: true);
            moved = true;
        }
        finally
        {
            if (!moved)
            {
                try
                {
                    if (fs.File.Exists(tempPath))
                    {
                        fs.File.Delete(tempPath);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    // Best-effort temp cleanup; preserve the original write/move/cancellation failure.
                }
            }
        }
    }
}
