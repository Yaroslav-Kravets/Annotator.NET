// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using Annotator.NET.Models;
using YamlDotNet.RepresentationModel;

public static class YoloImporter
{
    public static AnnotationProject ImportFromDataYaml(string dataYamlPath)
    {
        var datasetRoot = Path.GetDirectoryName(Path.GetFullPath(dataYamlPath))
                          ?? throw new InvalidOperationException("Invalid data.yaml path.");

        using var reader = new StreamReader(dataYamlPath);
        var yaml = new YamlStream();
        yaml.Load(reader);
        if (yaml.Documents.Count == 0)
        {
            return new AnnotationProject();
        }

        var root = (YamlMappingNode)yaml.Documents[0].RootNode;
        var pathNode = GetScalar(root, "path");
        if (!string.IsNullOrWhiteSpace(pathNode))
        {
            datasetRoot = Path.IsPathRooted(pathNode)
                ? pathNode
                : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(dataYamlPath)!, pathNode));
        }

        var project = new AnnotationProject { Classes = ParseNames(root) };

        var trainSpec = GetNode(root, "train");
        var valSpec = GetNode(root, "val");

        ImportSplit(project, datasetRoot, trainSpec, DatasetSplit.Train);
        if (valSpec is not null)
        {
            ImportSplit(project, datasetRoot, valSpec, DatasetSplit.Val);
        }

        return project;
    }

    private static void ImportSplit(AnnotationProject project, string datasetRoot, YamlNode? spec, DatasetSplit split)
    {
        if (spec is null)
        {
            return;
        }

        foreach (var imagePath in ResolveImagePaths(datasetRoot, spec))
        {
            var full = Path.GetFullPath(imagePath);
            if (project.Images.Any(i => string.Equals(i.AbsolutePath, full, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var item = new ImageItem { AbsolutePath = full, Split = split };
            var labelPath = LabelPathForImage(datasetRoot, full);
            if (File.Exists(labelPath))
            {
                foreach (var line in File.ReadAllLines(labelPath))
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    if (YoloFormat.TryParseLine(line.Trim(), out _, out var ann))
                    {
                        item.Annotations.Add(ann);
                    }
                }
            }

            project.Images.Add(item);
        }
    }

    private static List<LabelClass> ParseNames(YamlMappingNode root)
    {
        var result = new List<LabelClass>();
        if (!root.Children.TryGetValue(new YamlScalarNode("names"), out var namesNode))
        {
            return result;
        }

        if (namesNode is YamlSequenceNode seq)
        {
            for (var i = 0; i < seq.Children.Count; i++)
            {
                var name = ((YamlScalarNode)seq.Children[i]).Value ?? $"class{i}";
                result.Add(new LabelClass { Id = i, Name = name, ColorArgb = DefaultColor(i) });
            }

            return result;
        }

        if (namesNode is YamlMappingNode map)
        {
            foreach (var pair in map.Children)
            {
                var id = int.Parse(((YamlScalarNode)pair.Key).Value!);
                var name = ((YamlScalarNode)pair.Value).Value ?? $"class{id}";
                result.Add(new LabelClass { Id = id, Name = name, ColorArgb = DefaultColor(id) });
            }
        }

        return result.OrderBy(c => c.Id).ToList();
    }

    private static IEnumerable<string> ResolveImagePaths(string datasetRoot, YamlNode spec)
    {
        if (spec is YamlScalarNode scalar)
        {
            var value = scalar.Value ?? string.Empty;
            if (value.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                var listFile = Path.IsPathRooted(value)
                    ? value
                    : Path.Combine(datasetRoot, value);
                if (File.Exists(listFile))
                {
                    foreach (var line in File.ReadAllLines(listFile))
                    {
                        if (string.IsNullOrWhiteSpace(line))
                        {
                            continue;
                        }

                        var p = Path.IsPathRooted(line.Trim())
                            ? line.Trim()
                            : Path.Combine(datasetRoot, line.Trim());
                        if (File.Exists(p))
                        {
                            yield return p;
                        }
                    }
                }

                yield break;
            }

            var dir = Path.IsPathRooted(value) ? value : Path.Combine(datasetRoot, value);
            if (Directory.Exists(dir))
            {
                foreach (var file in ImageFileScanner.FromFolder(dir))
                {
                    yield return file;
                }
            }

            yield break;
        }

        if (spec is YamlSequenceNode list)
        {
            foreach (var child in list.Children)
            {
                foreach (var p in ResolveImagePaths(datasetRoot, child))
                {
                    yield return p;
                }
            }
        }
    }

    private static string LabelPathForImage(string datasetRoot, string imagePath)
    {
        var rel = Path.GetRelativePath(datasetRoot, imagePath);
        var parts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToList();
        var imagesIdx = parts.FindIndex(p => p.Equals("images", StringComparison.OrdinalIgnoreCase));
        if (imagesIdx >= 0)
        {
            parts[imagesIdx] = "labels";
        }

        var labelRel = Path.Combine(parts.ToArray());
        var labelDir = Path.GetDirectoryName(labelRel) ?? "labels";
        var baseName = Path.GetFileNameWithoutExtension(imagePath) + ".txt";
        return Path.Combine(datasetRoot, labelDir, baseName);
    }

    private static string? GetScalar(YamlMappingNode root, string key)
    {
        return root.Children.TryGetValue(new YamlScalarNode(key), out var node) && node is YamlScalarNode s
            ? s.Value
            : null;
    }

    private static YamlNode? GetNode(YamlMappingNode root, string key)
    {
        return root.Children.TryGetValue(new YamlScalarNode(key), out var node) ? node : null;
    }

    private static string DefaultColor(int id)
    {
        var colors = new[]
        {
            "#FF4FC3F7", "#FFFFB74D", "#FF81C784", "#FFE57373", "#FFBA68C8", "#FF9575CD",
        };
        return colors[id % colors.Length];
    }
}
