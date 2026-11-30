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
    public static AnnotationProject ImportFromDataYaml(string dataYamlPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataYamlPath);

        var fs = AppIo.FileSystem;
        var fullYamlPath = fs.Path.GetFullPath(dataYamlPath);
        if (!fs.File.Exists(fullYamlPath))
        {
            throw Fail($"File not found: {dataYamlPath}");
        }

        var root = LoadYamlRoot(fs, fullYamlPath);
        var yamlDir = fs.Path.GetDirectoryName(fullYamlPath)
                      ?? throw new InvalidOperationException("Invalid data.yaml path.");
        var datasetRoot = ResolveDatasetRoot(fs, yamlDir, root);

        var classes = ParseNames(root);
        var project = new AnnotationProject { Classes = classes };
        var knownClassIds = classes.Select(c => c.Id).ToHashSet();
        var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var seenImages = new HashSet<string>(pathComparer);

        ImportSplit(fs, datasetRoot, "train", GetNode(root, "train"), project, knownClassIds, seenImages);
        ImportSplit(fs, datasetRoot, "val", GetNode(root, "val"), project, knownClassIds, seenImages);

        if (project.Images.Count == 0)
        {
            throw Fail("No images were found in this YOLO dataset.");
        }

        return project;
    }

    private static ProjectValidationException Fail(string message)
    {
        var vr = new ValidationResult();
        vr.AddError(message);
        return new ProjectValidationException(vr);
    }

    private static YamlMappingNode LoadYamlRoot(IFileSystem fs, string fullYamlPath)
    {
        try
        {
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

    private static void ImportSplit(
        IFileSystem fs,
        string datasetRoot,
        string splitName,
        YamlNode? spec,
        AnnotationProject project,
        HashSet<int> knownClassIds,
        HashSet<string> seenImages)
    {
        if (spec is null)
        {
            return;
        }

        foreach (var fullImagePath in ResolveImagePaths(fs, datasetRoot, splitName, spec))
        {
            if (!seenImages.Add(fullImagePath))
            {
                continue;
            }

            var item = new ImageItem { AbsolutePath = fullImagePath };
            var labelPath = LabelPathForImage(fs, datasetRoot, fullImagePath);
            if (fs.File.Exists(labelPath))
            {
                ReadLabelsForImage(fs, labelPath, item, knownClassIds);
            }

            project.Images.Add(item);
        }
    }

    private static void ReadLabelsForImage(
        IFileSystem fs,
        string labelPath,
        ImageItem item,
        HashSet<int> knownClassIds)
    {
        var labelFileName = fs.Path.GetFileName(labelPath);
        string[] lines;
        try
        {
            lines = fs.File.ReadAllLines(labelPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Fail($"{labelFileName}: could not read label file ({ex.Message}).");
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            if (!YoloFormat.TryParseLine(trimmed, out var classId, out var ann, out var errorReason))
            {
                throw Fail($"{labelFileName}, line {i + 1}: {errorReason}.");
            }

            if (!knownClassIds.Contains(classId))
            {
                throw Fail($"{labelFileName}, line {i + 1}: unknown class id {classId}.");
            }

            item.Annotations.Add(ann);
        }
    }

    private static IEnumerable<string> ResolveImagePaths(
        IFileSystem fs,
        string datasetRoot,
        string splitName,
        YamlNode spec)
    {
        if (spec is YamlScalarNode scalar)
        {
            var value = scalar.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(value))
            {
                throw Fail($"data.yaml '{splitName}' path is empty.");
            }

            if (value.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                return ResolveImageListFile(fs, datasetRoot, splitName, value);
            }

            var dir = fs.Path.IsPathRooted(value) ? value : fs.Path.Combine(datasetRoot, value);
            if (!fs.Directory.Exists(dir))
            {
                throw Fail($"data.yaml '{splitName}': folder not found ({dir}).");
            }

            var images = ImageFileScanner.FromFolder(dir).ToList();
            foreach (var file in images)
            {
                if (fs.FileInfo.New(file).Length == 0)
                {
                    throw Fail($"{fs.Path.GetFileName(file)}: image file is empty.");
                }
            }

            return images;
        }

        if (spec is YamlSequenceNode list)
        {
            var results = new List<string>();
            foreach (var child in list.Children)
            {
                results.AddRange(ResolveImagePaths(fs, datasetRoot, splitName, child));
            }

            return results;
        }

        throw Fail($"data.yaml '{splitName}' must be a path or list of paths.");
    }

    private static List<string> ResolveImageListFile(
        IFileSystem fs,
        string datasetRoot,
        string splitName,
        string value)
    {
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
            var trimmed = lines[i].Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            var path = fs.Path.IsPathRooted(trimmed)
                ? fs.Path.GetFullPath(trimmed)
                : fs.Path.GetFullPath(fs.Path.Combine(datasetRoot, trimmed));
            if (!ImageFileScanner.IsSupportedImagePath(path))
            {
                throw Fail($"{listName}, line {i + 1}: unsupported image file '{trimmed}'.");
            }

            if (!fs.File.Exists(path))
            {
                throw Fail($"{listName}, line {i + 1}: image file not found '{trimmed}'.");
            }

            if (fs.FileInfo.New(path).Length == 0)
            {
                throw Fail($"{listName}, line {i + 1}: image file is empty '{trimmed}'.");
            }

            paths.Add(path);
        }

        return paths;
    }

    private static string LabelPathForImage(IFileSystem fs, string datasetRoot, string imagePath)
    {
        var rel = fs.Path.GetRelativePath(datasetRoot, imagePath);
        var parts = rel.Split(fs.Path.DirectorySeparatorChar, fs.Path.AltDirectorySeparatorChar).ToList();
        var imagesIdx = parts.FindIndex(p => p.Equals("images", StringComparison.OrdinalIgnoreCase));
        if (imagesIdx >= 0)
        {
            parts[imagesIdx] = "labels";
        }

        var labelRel = fs.Path.Combine(parts.ToArray());
        var labelDir = fs.Path.GetDirectoryName(labelRel);
        if (string.IsNullOrEmpty(labelDir))
        {
            labelDir = "labels";
        }

        var baseName = fs.Path.GetFileNameWithoutExtension(imagePath) + ".txt";
        return fs.Path.Combine(datasetRoot, labelDir, baseName);
    }

    private static YamlNode? GetNode(YamlMappingNode root, string key)
    {
        return root.Children.TryGetValue(new YamlScalarNode(key), out var node) ? node : null;
    }
}
