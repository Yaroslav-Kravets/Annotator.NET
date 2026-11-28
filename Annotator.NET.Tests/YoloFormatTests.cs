// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Xunit;

public class YoloFormatTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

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
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images = { new ImageItem { AbsolutePath = imagePath } },
        };
        project.Images[0].Annotations.Add(new Annotation
        {
            ClassId = 0,
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.25, Y = 0.25, Width = 0.5, Height = 0.5 },
        });

        YoloExporter.Export(project, exportRoot);
        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "detect", "data.yaml")));
        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "segment", "data.yaml")));
        Assert.False(fs.Directory.Exists(fs.Path.Combine(exportRoot, "detect", "images", "val")));
        Assert.False(fs.Directory.Exists(fs.Path.Combine(exportRoot, "segment", "images", "val")));
    }
}
