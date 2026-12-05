// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.Globalization;
using System.IO.Abstractions;
using Annotator.NET.Models;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

public static class YoloImporter
{
    public static (AnnotationProject Project, ValidationResult Validation) ImportFromDataYaml(
        IFileSystem fileSystem,
        string dataYamlPath,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataYamlPath);

        cancellationToken.ThrowIfCancellationRequested();
        var fs = fileSystem;
        var fullYamlPath = fs.Path.GetFullPath(dataYamlPath);
        if (!fs.File.Exists(fullYamlPath))
        {
            throw Fail($"File not found: {dataYamlPath}");
        }

        var root = LoadYamlRoot(fs, fullYamlPath, cancellationToken);
        var yamlDir = fs.Path.GetDirectoryName(fullYamlPath)
                      ?? throw new InvalidOperationException("Invalid data.yaml path.");
        var datasetRoot = ResolveDatasetRoot(fs, yamlDir, root);

        var classes = ParseNames(root);
        var project = new AnnotationProject { Classes = classes };
        var validation = new ValidationResult();
        var knownClassIds = classes.Select(c => c.Id).ToHashSet();
        var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var seenImages = new HashSet<string>(pathComparer);
        var imagePaths = new List<string>();

        CollectSplitImagePaths(fs, datasetRoot, "train", GetNode(root, "train"), seenImages, imagePaths, validation, cancellationToken);
        CollectSplitImagePaths(fs, datasetRoot, "val", GetNode(root, "val"), seenImages, imagePaths, validation, cancellationToken);

        for (var i = 0; i < imagePaths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fullImagePath = imagePaths[i];
            var item = new ImageItem { AbsolutePath = fullImagePath };
            var labelPath = LabelPathForImage(fs, datasetRoot, fullImagePath);
            if (fs.File.Exists(labelPath))
            {
                ReadLabelsForImage(fs, labelPath, item, knownClassIds, validation, cancellationToken);
            }

            project.Images.Add(item);
            progress?.Report(new OperationProgress(
                i + 1,
                imagePaths.Count,
                $"Importing YOLO dataset ({i + 1} / {imagePaths.Count})..."));
        }

        if (project.Images.Count == 0)
        {
            validation.AddError("No images were found in this YOLO dataset.");
            throw new ProjectValidationException(validation);
        }

        return (project, validation);
    }

    private static ProjectValidationException Fail(string message)
    {
        var vr = new ValidationResult();
        vr.AddError(message);
        return new ProjectValidationException(vr);
    }

    private static YamlMappingNode LoadYamlRoot(IFileSystem fs, string fullYamlPath, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var stream = fs.File.OpenRead(fullYamlPath);
            using var reader = new StreamReader(stream);
            var yaml = new YamlStream();
            yaml.Load(reader);
            if (yaml.Documents.Count == 0 || yaml.Documents[0].RootNode is not YamlMappingNode mapping)
            {
                throw Fail("data.yaml must contain a non-empty YAML mapping.");
            }

            return mapping;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or YamlException)
        {
            throw Fail($"Could not read data.yaml: {ex.Message}");
        }
    }

    private static string ResolveDatasetRoot(IFileSystem fs, string yamlDir, YamlMappingNode root)
    {
        var pathKey = new YamlScalarNode("path");
        if (!root.Children.TryGetValue(pathKey, out var node))
        {
            return yamlDir;
        }

        if (node is not YamlScalarNode scalar)
        {
            throw Fail("data.yaml 'path' must be a string.");
        }

        var pathValue = scalar.Value?.Trim();
        if (string.IsNullOrEmpty(pathValue))
        {
            return yamlDir;
        }

        return fs.Path.IsPathRooted(pathValue)
            ? fs.Path.GetFullPath(pathValue)
            : fs.Path.GetFullPath(fs.Path.Combine(yamlDir, pathValue));
    }

    private static List<LabelClass> ParseNames(YamlMappingNode root)
    {
        if (!root.Children.TryGetValue(new YamlScalarNode("names"), out var namesNode))
        {
            throw Fail("data.yaml is missing 'names'.");
        }

        var result = new List<LabelClass>();
        if (namesNode is YamlSequenceNode seq)
        {
            for (var i = 0; i < seq.Children.Count; i++)
            {
                if (seq.Children[i] is not YamlScalarNode scalar || string.IsNullOrWhiteSpace(scalar.Value))
                {
                    throw Fail($"data.yaml names[{i}] is invalid or empty.");
                }

                result.Add(new LabelClass
                {
                    Id = i,
                    Name = scalar.Value.Trim(),
                    ColorArgb = ClassColors.ForId(i),
                });
            }
        }
        else if (namesNode is YamlMappingNode map)
        {
            var seenIds = new HashSet<int>();
            foreach (var pair in map.Children)
            {
                if (pair.Key is not YamlScalarNode keyNode
                    || !int.TryParse(keyNode.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                    || id < 0)
                {
                    throw Fail("data.yaml 'names' contains an invalid class id.");
                }

                if (!seenIds.Add(id))
                {
                    throw Fail($"data.yaml 'names' contains duplicate class id {id}.");
                }

                if (pair.Value is not YamlScalarNode valNode || string.IsNullOrWhiteSpace(valNode.Value))
                {
                    throw Fail($"data.yaml names[{id}] is invalid or empty.");
                }

                result.Add(new LabelClass
                {
                    Id = id,
                    Name = valNode.Value.Trim(),
                    ColorArgb = ClassColors.ForId(id),
                });
            }
        }
        else
        {
            throw Fail("data.yaml 'names' must be a list or id mapping.");
        }

        if (result.Count == 0)
        {
            throw Fail("data.yaml 'names' must contain at least one class.");
        }

        return result.OrderBy(c => c.Id).ToList();
    }

    private static void CollectSplitImagePaths(
        IFileSystem fs,
        string datasetRoot,
        string splitName,
        YamlNode? spec,
        HashSet<string> seenImages,
        List<string> collectedPaths,
        ValidationResult validation,
        CancellationToken cancellationToken)
    {
        if (spec is null)
        {
            return;
        }

        foreach (var fullImagePath in ResolveImagePaths(fs, datasetRoot, splitName, spec, validation, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (seenImages.Add(fullImagePath))
            {
                collectedPaths.Add(fullImagePath);
            }
        }
    }

    private static void ReadLabelsForImage(
        IFileSystem fs,
        string labelPath,
        ImageItem item,
        HashSet<int> knownClassIds,
        ValidationResult validation,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var labelFileName = fs.Path.GetFileName(labelPath);
        string[] lines;
        try
        {
            lines = fs.File.ReadAllLines(labelPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            validation.AddWarning($"{labelFileName}: could not read label file ({ex.Message}); imported image without labels.");
            return;
        }

        for (var i = 0; i < lines.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var trimmed = lines[i].Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            if (!YoloFormat.TryParseLine(trimmed, out var classId, out var ann, out var errorReason))
            {
                validation.AddWarning($"{labelFileName}, line {i + 1}: skipped ({errorReason}).");
                continue;
            }

            if (!knownClassIds.Contains(classId))
            {
                validation.AddWarning($"{labelFileName}, line {i + 1}: skipped unknown class id {classId}.");
                continue;
            }

            item.Annotations.Add(ann);
        }
    }

    private static IEnumerable<string> ResolveImagePaths(
        IFileSystem fs,
        string datasetRoot,
        string splitName,
        YamlNode spec,
        ValidationResult validation,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (spec is YamlScalarNode scalar)
        {
            var value = scalar.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(value))
            {
                throw Fail($"data.yaml '{splitName}' path is empty.");
            }

            if (value.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                return ResolveImageListFile(fs, datasetRoot, splitName, value, validation, cancellationToken);
            }

            var dir = fs.Path.IsPathRooted(value) ? value : fs.Path.Combine(datasetRoot, value);
            if (!fs.Directory.Exists(dir))
            {
                throw Fail($"data.yaml '{splitName}': folder not found ({dir}).");
            }

            var validImages = new List<string>();
            foreach (var file in ImageFileScanner.FromFolder(fs, dir, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (fs.FileInfo.New(file).Length == 0)
                {
                    validation.AddWarning($"{fs.Path.GetFileName(file)}: skipped empty image file.");
                    continue;
                }

                validImages.Add(file);
            }

            return validImages;
        }

        if (spec is YamlSequenceNode list)
        {
            var results = new List<string>();
            foreach (var child in list.Children)
            {
                results.AddRange(ResolveImagePaths(fs, datasetRoot, splitName, child, validation, cancellationToken));
            }

            return results;
        }

        throw Fail($"data.yaml '{splitName}' must be a path or list of paths.");
    }

    private static List<string> ResolveImageListFile(
        IFileSystem fs,
        string datasetRoot,
        string splitName,
        string value,
        ValidationResult validation,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var listFile = fs.Path.IsPathRooted(value) ? value : fs.Path.Combine(datasetRoot, value);
        if (!fs.File.Exists(listFile))
        {
            throw Fail($"data.yaml '{splitName}': image list file not found ({listFile}).");
        }

        var listName = fs.Path.GetFileName(listFile);
        string[] lines;
        try
        {
            lines = fs.File.ReadAllLines(listFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Fail($"{listName}: could not read image list ({ex.Message}).");
        }

        var paths = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var trimmed = lines[i].Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            var path = fs.Path.IsPathRooted(trimmed)
                ? fs.Path.GetFullPath(trimmed)
                : fs.Path.GetFullPath(fs.Path.Combine(datasetRoot, trimmed));
            if (!ImageFileScanner.IsSupportedImagePath(fs, path))
            {
                validation.AddWarning($"{listName}, line {i + 1}: skipped unsupported image file '{trimmed}'.");
                continue;
            }

            if (!fs.File.Exists(path))
            {
                validation.AddWarning($"{listName}, line {i + 1}: skipped missing image file '{trimmed}'.");
                continue;
            }

            if (fs.FileInfo.New(path).Length == 0)
            {
                validation.AddWarning($"{listName}, line {i + 1}: skipped empty image file '{trimmed}'.");
                continue;
            }

            paths.Add(path);
        }

        return paths;
    }

    internal static string LabelPathForImage(IFileSystem fs, string datasetRoot, string imagePath)
    {
        var rel = fs.Path.GetRelativePath(datasetRoot, imagePath);
        var isRooted = fs.Path.IsPathRooted(rel);
        var root = isRooted ? (fs.Path.GetPathRoot(imagePath) ?? string.Empty) : datasetRoot;
        var subPath = isRooted ? imagePath[root.Length..] : rel;

        var parts = subPath.Split(
            new[] { fs.Path.DirectorySeparatorChar, fs.Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parts.Count > 1)
        {
            var imagesIdx = parts.FindLastIndex(
                parts.Count - 2,
                p => p.Equals("images", StringComparison.OrdinalIgnoreCase));
            if (imagesIdx >= 0)
            {
                parts[imagesIdx] = "labels";
            }
        }

        var labelDir = parts.Count > 1
            ? fs.Path.Combine(parts.Take(parts.Count - 1).ToArray())
            : string.Empty;
        if (!isRooted && string.IsNullOrEmpty(labelDir))
        {
            labelDir = "labels";
        }

        var baseName = fs.Path.GetFileNameWithoutExtension(imagePath) + ".txt";
        return string.IsNullOrEmpty(labelDir)
            ? fs.Path.Combine(root, baseName)
            : fs.Path.Combine(root, labelDir, baseName);
    }

    private static YamlNode? GetNode(YamlMappingNode root, string key)
    {
        return root.Children.TryGetValue(new YamlScalarNode(key), out var node) ? node : null;
    }
}
