// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using Annotator.NET.Models;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

public static class YoloExporter
{
    public static void Export(AnnotationProject project, string rootFolder)
    {
        Directory.CreateDirectory(rootFolder);
        var detectRoot = Path.Combine(rootFolder, "detect");
        var segmentRoot = Path.Combine(rootFolder, "segment");

        ExportDataset(project, detectRoot, detect: true);
        ExportDataset(project, segmentRoot, detect: false);
    }

    private static void ExportDataset(AnnotationProject project, string datasetRoot, bool detect)
    {
        EnsureDirs(datasetRoot);

        foreach (var image in project.Images)
        {
            var destImageDir = Path.Combine(datasetRoot, "images", "train");
            var destName = Path.GetFileName(image.AbsolutePath);
            var destImage = Path.Combine(destImageDir, destName);

            if (File.Exists(image.AbsolutePath))
            {
                LinkOrCopy(image.AbsolutePath, destImage);
            }

            var labelDir = Path.Combine(datasetRoot, "labels", "train");
            var labelPath = Path.Combine(labelDir, Path.GetFileNameWithoutExtension(destName) + ".txt");
            var lines = BuildLabelLines(image, detect);
            File.WriteAllLines(labelPath, lines);
        }

        WriteDataYaml(datasetRoot, project.Classes);
    }

    private static void EnsureDirs(string datasetRoot)
    {
        Directory.CreateDirectory(Path.Combine(datasetRoot, "images", "train"));
        Directory.CreateDirectory(Path.Combine(datasetRoot, "labels", "train"));
    }

    private static List<string> BuildLabelLines(ImageItem image, bool detect)
    {
        var lines = new List<string>();
        foreach (var ann in image.Annotations)
        {
            if (detect)
            {
                if (ann.Kind == AnnotationKind.Box && ann.Box is null)
                {
                    continue;
                }

                var box = ann.Kind == AnnotationKind.Box
                    ? ann.Box!
                    : YoloFormat.PolygonToBoundingBox(ann.PolygonPoints);
                lines.Add(YoloFormat.FormatDetectLine(ann.ClassId, box));
            }
            else
            {
                if (ann.Kind == AnnotationKind.Box && ann.Box is null)
                {
                    continue;
                }

                var points = ann.Kind == AnnotationKind.Polygon
                    ? ann.PolygonPoints
                    : YoloFormat.BoxToPolygon(ann.Box!);
                lines.Add(YoloFormat.FormatSegmentLine(ann.ClassId, points));
            }
        }

        return lines;
    }

    private static void WriteDataYaml(string datasetRoot, IReadOnlyList<LabelClass> classes)
    {
        var names = classes.OrderBy(c => c.Id).ToDictionary(c => c.Id, c => c.Name);
        var dict = new Dictionary<string, object?>
        {
            ["path"] = datasetRoot,
            ["train"] = "images/train",
            ["val"] = "images/train",
            ["names"] = names,
        };

        var serializer = new SerializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build();
        File.WriteAllText(Path.Combine(datasetRoot, "data.yaml"), serializer.Serialize(dict));
    }

    private static void LinkOrCopy(string source, string dest)
    {
        if (File.Exists(dest))
        {
            return;
        }

        File.Copy(source, dest);
    }
}
