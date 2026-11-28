// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Models;
using Annotator.NET.Services;
using Xunit;

public class YoloFormatTests
{
    [Fact]
    public void Box_round_trip_normalized_coordinates()
    {
        var box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 };
        var line = YoloFormat.FormatDetectLine(2, box);
        Assert.True(YoloFormat.TryParseLine(line, out var classId, out var ann));
        Assert.Equal(2, classId);
        Assert.Equal(AnnotationKind.Box, ann.Kind);
        Assert.NotNull(ann.Box);
        Assert.InRange(ann.Box!.X, 0.099, 0.101);
        Assert.InRange(ann.Box.Y, 0.199, 0.201);
    }

    [Fact]
    public void Polygon_parses_segment_line()
    {
        var line = "1 0.1 0.2 0.3 0.4 0.5 0.6";
        Assert.True(YoloFormat.TryParseLine(line, out _, out var ann));
        Assert.Equal(AnnotationKind.Polygon, ann.Kind);
        Assert.Equal(6, ann.PolygonPoints.Count);
    }

    [Fact]
    public void Export_creates_detect_and_segment_yaml()
    {
        var dir = Path.Combine(Path.GetTempPath(), "annotator-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var project = new AnnotationProject
            {
                Classes = { new LabelClass { Id = 0, Name = "cat" } },
                Images = { new ImageItem { AbsolutePath = CreateTinyPng(dir) } },
            };
            project.Images[0].Annotations.Add(new Annotation
            {
                ClassId = 0,
                Kind = AnnotationKind.Box,
                Box = new NormalizedBox { X = 0.25, Y = 0.25, Width = 0.5, Height = 0.5 },
            });

            YoloExporter.Export(project, dir);
            Assert.True(File.Exists(Path.Combine(dir, "detect", "data.yaml")));
            Assert.True(File.Exists(Path.Combine(dir, "segment", "data.yaml")));
            Assert.False(Directory.Exists(Path.Combine(dir, "detect", "images", "val")));
            Assert.False(Directory.Exists(Path.Combine(dir, "segment", "images", "val")));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }

    private static string CreateTinyPng(string dir)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "sample.png");

        // minimal valid 1x1 PNG
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        File.WriteAllBytes(path, png);
        return path;
    }
}
