// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

public static class FileFormat
{
    public const string ProjectExtension = ".annotator.json";
    public const string ClassesExtension = ".annotator-classes.json";
    public const int SupportedVersion = 1;

    public static void EnsureExtension(string path, string requiredExtension)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(requiredExtension);

        if (!path.EndsWith(requiredExtension, StringComparison.OrdinalIgnoreCase))
        {
            var vr = new ValidationResult();
            vr.AddError($"File must use extension {requiredExtension}.");
            throw new ProjectValidationException(vr);
        }
    }

    public static string AppendExtensionIfMissing(string path, string requiredExtension)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(requiredExtension);

        if (string.IsNullOrWhiteSpace(path)
            || path.EndsWith(requiredExtension, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        return path + requiredExtension;
    }

    public static string SuggestedBaseName(string? lastPath, string untitledBase, string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(untitledBase);
        ArgumentNullException.ThrowIfNull(extension);

        if (string.IsNullOrWhiteSpace(lastPath))
        {
            return untitledBase;
        }

        var name = Path.GetFileName(lastPath);
        if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            return name[..^extension.Length];
        }

        return Path.GetFileNameWithoutExtension(name);
    }
}
