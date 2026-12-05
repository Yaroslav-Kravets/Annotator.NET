// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.IO.Abstractions;

internal static class AtomicFileWriter
{
    public static void WriteAllTextAtomic(
        IFileSystem fileSystem,
        string path,
        string content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);

        cancellationToken.ThrowIfCancellationRequested();

        var directory = fileSystem.Path.GetDirectoryName(path);
        var fileName = fileSystem.Path.GetFileName(path);
        var tempName = $".{fileName}.{Guid.NewGuid():N}.tmp";
        var tempPath = string.IsNullOrEmpty(directory)
            ? tempName
            : fileSystem.Path.Combine(directory, tempName);

        var moved = false;
        try
        {
            fileSystem.File.WriteAllText(tempPath, content);
            cancellationToken.ThrowIfCancellationRequested();
            fileSystem.File.Move(tempPath, path, overwrite: true);
            moved = true;
        }
        finally
        {
            if (!moved)
            {
                try
                {
                    if (fileSystem.File.Exists(tempPath))
                    {
                        fileSystem.File.Delete(tempPath);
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
