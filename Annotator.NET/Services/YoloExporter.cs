// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.IO.Abstractions;
using Annotator.NET.Models;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

public static class YoloExporter
{
    public static void Export(AnnotationProject project, string rootFolder)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(rootFolder);

        var fs = AppIo.FileSystem;
        fs.Directory.CreateDirectory(rootFolder);
        var detectRoot = fs.Path.Combine(rootFolder, "detect");
        var segmentRoot = fs.Path.Combine(rootFolder, "segment");
        var entries = BuildExportPlan(fs, project.Images, detectRoot, segmentRoot);

        ExportDataset(entries, project.Classes, detectRoot, detect: true);
        ExportDataset(entries, project.Classes, segmentRoot, detect: false);
    }

    private static List<ExportEntry> BuildExportPlan(
        IFileSystem fs,
        IReadOnlyList<ImageItem> images,
        string detectRoot,
        string segmentRoot)
    {
        var entries = new List<ExportEntry>();
        var usedStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var detectImagesDir = fs.Path.GetFullPath(fs.Path.Combine(detectRoot, "images", "train"));
        var segmentImagesDir = fs.Path.GetFullPath(fs.Path.Combine(segmentRoot, "images", "train"));
        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        foreach (var image in images)
        {
            if (string.IsNullOrWhiteSpace(image.AbsolutePath) || !fs.File.Exists(image.AbsolutePath))
            {
                continue;
            }

            var fullSrc = fs.Path.GetFullPath(image.AbsolutePath);
            var srcDir = fs.Path.GetDirectoryName(fullSrc);
            if (string.Equals(srcDir, detectImagesDir, pathComparison)
                || string.Equals(srcDir, segmentImagesDir, pathComparison))
            {
                throw new InvalidOperationException("Export destination cannot be the same folder as source images.");
            }

            var ext = fs.Path.GetExtension(fullSrc);
            var rawStem = fs.Path.GetFileNameWithoutExtension(fullSrc);
            var stem = AllocateUniqueStem(rawStem, usedStems);
            entries.Add(new ExportEntry(image, stem + ext, stem));
        }

        return entries;
    }

    private static string AllocateUniqueStem(string rawStem, HashSet<string> usedStems)
    {
        var baseStem = string.IsNullOrWhiteSpace(rawStem) ? "image" : rawStem;
        if (usedStems.Add(baseStem))
        {
            return baseStem;
        }

        var suffix = 2;
        while (true)
        {
            var candidate = $"{baseStem}_{suffix}";
            if (usedStems.Add(candidate))
            {
                return candidate;
            }

            suffix++;
        }
    }

    private static void ExportDataset(
        IReadOnlyList<ExportEntry> entries,
        IReadOnlyList<LabelClass> classes,
        string datasetRoot,
        bool detect)
    {
        var fs = AppIo.FileSystem;
        var destImageDir = fs.Path.Combine(datasetRoot, "images", "train");
        var labelDir = fs.Path.Combine(datasetRoot, "labels", "train");
        RecreateDirectory(fs, destImageDir);
        RecreateDirectory(fs, labelDir);

        foreach (var entry in entries)
        {
            var destImage = fs.Path.Combine(destImageDir, entry.DestImageFileName);
            CopyImage(entry.Image.AbsolutePath, destImage);

            var labelPath = fs.Path.Combine(labelDir, entry.LabelStem + ".txt");
            var lines = BuildLabelLines(entry.Image, detect);
            fs.File.WriteAllLines(labelPath, lines);
        }

        WriteDataYaml(datasetRoot, classes);
    }

    private static void RecreateDirectory(IFileSystem fs, string path)
    {
        if (fs.Directory.Exists(path))
        {
            fs.Directory.Delete(path, recursive: true);
        }

        fs.Directory.CreateDirectory(path);
    }

    private static List<string> BuildLabelLines(ImageItem image, bool detect)
    {
        var lines = new List<string>();
        foreach (var ann in image.Annotations)
        {
            if (detect)
            {
                if (ann.Kind == AnnotationKind.Box && ann.Box is not null)
                {
                    lines.Add(YoloFormat.FormatDetectLine(ann.ClassId, ann.Box));
                }
                else if (ann.Kind == AnnotationKind.Polygon && ann.PolygonPoints.Count >= 6)
                {
                    var box = YoloFormat.PolygonToBoundingBox(ann.PolygonPoints);
                    lines.Add(YoloFormat.FormatDetectLine(ann.ClassId, box));
                }
            }
            else
            {
                if (ann.Kind == AnnotationKind.Polygon && ann.PolygonPoints.Count >= 6)
                {
                    lines.Add(YoloFormat.FormatSegmentLine(ann.ClassId, ann.PolygonPoints));
                }
                else if (ann.Kind == AnnotationKind.Box && ann.Box is not null)
                {
                    var points = YoloFormat.BoxToPolygon(ann.Box);
                    lines.Add(YoloFormat.FormatSegmentLine(ann.ClassId, points));
                }
            }
        }

        return lines;
    }

    private static void WriteDataYaml(string datasetRoot, IReadOnlyList<LabelClass> classes)
    {
        var fs = AppIo.FileSystem;
        var names = classes.OrderBy(c => c.Id).ToDictionary(c => c.Id, c => c.Name);
        var dict = new Dictionary<string, object?>
        {
            ["path"] = ".",
            ["train"] = "images/train",
            ["val"] = "images/train",
            ["names"] = names,
        };

        var serializer = new SerializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build();
        fs.File.WriteAllText(fs.Path.Combine(datasetRoot, "data.yaml"), serializer.Serialize(dict));
    }

    private static void CopyImage(string source, string dest)
    {
        var fs = AppIo.FileSystem;
        fs.File.Copy(source, dest, overwrite: true);
    }

    private sealed record ExportEntry(ImageItem Image, string DestImageFileName, string LabelStem);
}
