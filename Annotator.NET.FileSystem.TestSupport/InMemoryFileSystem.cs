// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.FileSystem.TestSupport;

using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

public static class InMemoryFileSystem
{
    public const string Root = "/data/";

    public static MockFileSystem Create() => new();

    public static string UnderRoot(IFileSystem fileSystem, params string[] parts) =>
        fileSystem.Path.Combine(Root, fileSystem.Path.Combine(parts));

    public static string PreparePath(MockFileSystem fileSystem, params string[] parts)
    {
        var path = UnderRoot(fileSystem, parts);
        var parent = fileSystem.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent))
        {
            fileSystem.Directory.CreateDirectory(parent);
        }

        return path;
    }
}
