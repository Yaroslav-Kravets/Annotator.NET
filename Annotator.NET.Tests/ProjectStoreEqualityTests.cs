// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Models;
using Annotator.NET.Services;
using Xunit;

public class ProjectStoreEqualityTests
{
    [Fact]
    public void ContentEquals_throws_on_null_arguments()
    {
        var project = new AnnotationProject();
        Assert.Throws<ArgumentNullException>(() => ProjectStore.ContentEquals(null!, project));
        Assert.Throws<ArgumentNullException>(() => ProjectStore.ContentEquals(project, null!));
    }

    [Fact]
    public void ContentEquals_returns_true_for_same_reference_and_cloned_projects()
    {
        var project = CreateSampleProject();
        Assert.True(ProjectStore.ContentEquals(project, project));

        var clone = ProjectStore.Clone(project);
        Assert.True(ProjectStore.ContentEquals(project, clone));
    }

    [Fact]
    public void ContentEquals_detects_version_and_class_differences()
    {
        var baseline = CreateSampleProject();

        var diffVersion = ProjectStore.Clone(baseline);
        diffVersion.Version = 2;
        Assert.False(ProjectStore.ContentEquals(baseline, diffVersion));

        var diffClassCount = ProjectStore.Clone(baseline);
        diffClassCount.Classes.Add(new LabelClass { Id = 2, Name = "bird", ColorArgb = "#FFFFFFFF" });
        Assert.False(ProjectStore.ContentEquals(baseline, diffClassCount));

        var diffClassId = ProjectStore.Clone(baseline);
        diffClassId.Classes[0].Id = 99;
        Assert.False(ProjectStore.ContentEquals(baseline, diffClassId));

        var diffClassName = ProjectStore.Clone(baseline);
        diffClassName.Classes[0].Name = "lion";
        Assert.False(ProjectStore.ContentEquals(baseline, diffClassName));

        var diffClassColor = ProjectStore.Clone(baseline);
        diffClassColor.Classes[0].ColorArgb = "#FF000000";
        Assert.False(ProjectStore.ContentEquals(baseline, diffClassColor));
    }

    [Fact]
    public void ContentEquals_detects_image_and_annotation_differences()
    {
        var baseline = CreateSampleProject();

        var diffImageCount = ProjectStore.Clone(baseline);
        diffImageCount.Images.Add(new ImageItem { AbsolutePath = "/tmp/c.png" });
        Assert.False(ProjectStore.ContentEquals(baseline, diffImageCount));

        var diffPath = ProjectStore.Clone(baseline);
        diffPath.Images[0].AbsolutePath = "/tmp/other.png";
        Assert.False(ProjectStore.ContentEquals(baseline, diffPath));

        var diffAnnId = ProjectStore.Clone(baseline);
        diffAnnId.Images[0].Annotations[0].Id = Guid.NewGuid();
        Assert.False(ProjectStore.ContentEquals(baseline, diffAnnId));

        var diffClassId = ProjectStore.Clone(baseline);
        diffClassId.Images[0].Annotations[0].ClassId = 1;
        Assert.False(ProjectStore.ContentEquals(baseline, diffClassId));

        var diffKind = ProjectStore.Clone(baseline);
        diffKind.Images[0].Annotations[0].Kind = AnnotationKind.Polygon;
        Assert.False(ProjectStore.ContentEquals(baseline, diffKind));

        var diffNullBox = ProjectStore.Clone(baseline);
        diffNullBox.Images[0].Annotations[0].Box = null;
        Assert.False(ProjectStore.ContentEquals(baseline, diffNullBox));

        var diffBoxCoord = ProjectStore.Clone(baseline);
        diffBoxCoord.Images[0].Annotations[0].Box!.Width = 0.9;
        Assert.False(ProjectStore.ContentEquals(baseline, diffBoxCoord));

        var diffPolygonLen = ProjectStore.Clone(baseline);
        diffPolygonLen.Images[1].Annotations[0].PolygonPoints.Add(0.5);
        Assert.False(ProjectStore.ContentEquals(baseline, diffPolygonLen));

        var diffPolygonValue = ProjectStore.Clone(baseline);
        diffPolygonValue.Images[1].Annotations[0].PolygonPoints[2] = 0.85;
        Assert.False(ProjectStore.ContentEquals(baseline, diffPolygonValue));
    }

    private static AnnotationProject CreateSampleProject() => new()
    {
        Version = 1,
        Classes =
        [
            new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" },
            new LabelClass { Id = 1, Name = "dog", ColorArgb = "#FFFF8A65" },
        ],
        Images =
        [
            new ImageItem
            {
                AbsolutePath = "/tmp/a.png",
                Annotations =
                [
                    new Annotation
                    {
                        Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                        ClassId = 0,
                        Kind = AnnotationKind.Box,
                        Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
                    },
                ],
            },
            new ImageItem
            {
                AbsolutePath = "/tmp/b.png",
                Annotations =
                [
                    new Annotation
                    {
                        Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                        ClassId = 1,
                        Kind = AnnotationKind.Polygon,
                        PolygonPoints = [0.1, 0.1, 0.4, 0.1, 0.4, 0.4],
                    },
                ],
            },
        ],
    };
}
