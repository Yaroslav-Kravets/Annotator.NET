// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Models;
using Annotator.NET.Services;
using Xunit;

public class ValidationTests
{
    [Fact]
    public void ProjectValidator_rejects_unknown_class_on_annotation()
    {
        var p = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "a", ColorArgb = "#FF000000" }],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = "x.png",
                    Annotations =
                    [
                        new Annotation
                        {
                            ClassId = 9,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox
                            {
                                X = 0.1,
                                Y = 0.1,
                                Width = 0.2,
                                Height = 0.2,
                            },
                        },
                    ],
                },
            ],
        };
        var vr = ProjectValidator.Validate(p);
        Assert.False(vr.IsValid);
    }

    [Fact]
    public void ClassStore_round_trip()
    {
        var dir = Path.Combine(Path.GetTempPath(), "annotator-cls-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "labels.annotator-classes.json");
        try
        {
            ClassStore.Save([new LabelClass { Id = 0, Name = "bee", ColorArgb = "#FF4FC3F7" }], path);
            var (file, vr) = ClassStore.Load(path);
            Assert.True(vr.IsValid);
            Assert.Single(file.Classes);
            Assert.Equal("bee", file.Classes[0].Name);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ProjectStore_rejects_wrong_extension()
    {
        var ex = Assert.Throws<ProjectValidationException>(() => ProjectStore.Load("/tmp/foo.json"));
        Assert.Contains("annotator.json", ex.Message);
    }
}
