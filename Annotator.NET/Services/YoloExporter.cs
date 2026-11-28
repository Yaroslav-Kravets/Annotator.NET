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
        var fs = AppIo.FileSystem;
        fs.Directory.CreateDirectory(rootFolder);
        var detectRoot = fs.Path.Combine(rootFolder, "detect");
        var segmentRoot = fs.Path.Combine(rootFolder, "segment");

        ExportDataset(project, detectRoot, detect: true);
        ExportDataset(project, segmentRoot, detect: false);
    }

    private static void ExportDataset(AnnotationProject project, string datasetRoot, bool detect)
    {
        EnsureDirs(datasetRoot);

        var fs = AppIo.FileSystem;
        foreach (var image in project.Images)
        {
            var destImageDir = fs.Path.Combine(datasetRoot, "images", "train");
            var destName = fs.Path.GetFileName(image.AbsolutePath);
            var destImage = fs.Path.Combine(destImageDir, destName);

            if (fs.File.Exists(image.AbsolutePath))
            {
                LinkOrCopy(image.AbsolutePath, destImage);
            }

            var labelDir = fs.Path.Combine(datasetRoot, "labels", "train");
            var labelPath = fs.Path.Combine(labelDir, fs.Path.GetFileNameWithoutExtension(destName) + ".txt");
            var lines = BuildLabelLines(image, detect);
            fs.File.WriteAllLines(labelPath, lines);
        }

        WriteDataYaml(datasetRoot, project.Classes);
    }

    private static void EnsureDirs(string datasetRoot)
    {
        var fs = AppIo.FileSystem;
        fs.Directory.CreateDirectory(fs.Path.Combine(datasetRoot, "images", "train"));
        fs.Directory.CreateDirectory(fs.Path.Combine(datasetRoot, "labels", "train"));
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
        var fs = AppIo.FileSystem;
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
        fs.File.WriteAllText(fs.Path.Combine(datasetRoot, "data.yaml"), serializer.Serialize(dict));
    }

    private static void LinkOrCopy(string source, string dest)
    {
        var fs = AppIo.FileSystem;
        if (fs.File.Exists(dest))
        {
            return;
        }

        fs.File.Copy(source, dest);
    }
}
