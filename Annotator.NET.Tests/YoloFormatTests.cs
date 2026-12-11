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
        var line = "1 0.1 0.2 0.5 0.2 0.5 0.6";
        Assert.True(YoloFormat.TryParseLine(line, out _, out var ann));
        Assert.Equal(AnnotationKind.Polygon, ann.Kind);
        Assert.Equal(6, ann.PolygonPoints.Count);
    }

    [Fact]
    public void TryParseLine_rejects_collapsed_polygon_segment_line()
    {
        var line = "0 0.5 0.5 0.5 0.5 0.5 0.5 0.5 0.5";
        Assert.False(YoloFormat.TryParseLine(line, out _, out _, out var errorReason));
        Assert.Contains("zero or negligible area", errorReason, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_omits_zero_area_polygon_from_detect_and_segment_labels()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "flat.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = [0.2, 0.5, 0.5, 0.5, 0.8, 0.5],
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        var detectLabel = fs.Path.Combine(exportRoot, "detect", "labels", "train", "flat.txt");
        var segmentLabel = fs.Path.Combine(exportRoot, "segment", "labels", "train", "flat.txt");
        Assert.True(fs.File.Exists(detectLabel));
        Assert.Equal(string.Empty, fs.File.ReadAllText(detectLabel).Trim());
        Assert.True(fs.File.Exists(segmentLabel));
        Assert.Equal(string.Empty, fs.File.ReadAllText(segmentLabel).Trim());

        var (reimportedDetect, detectValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Empty(detectValidation.Warnings);
        Assert.Empty(reimportedDetect.Images[0].Annotations);

        var (reimportedSegment, segmentValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Empty(segmentValidation.Warnings);
        Assert.Empty(reimportedSegment.Images[0].Annotations);
    }

    [Fact]
    public void Export_creates_detect_and_segment_yaml()
    {
        using var scope = new TestFileSystemScope();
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

        YoloExporter.Export(fs, project, exportRoot);
        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "detect", "data.yaml")));
        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "segment", "data.yaml")));
        Assert.False(fs.Directory.Exists(fs.Path.Combine(exportRoot, "detect", "images", "val")));
        Assert.False(fs.Directory.Exists(fs.Path.Combine(exportRoot, "segment", "images", "val")));
        var yaml = fs.File.ReadAllText(fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.DoesNotContain("\"path\"", yaml, StringComparison.Ordinal);
        Assert.Contains("\"train\": \"images/train\"", yaml, StringComparison.Ordinal);
        Assert.Contains("\"val\": \"images/train\"", yaml, StringComparison.Ordinal);
        Assert.DoesNotContain(exportRoot, yaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_data_yaml_double_quotes_pyyaml_sensitive_class_names()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes =
            {
                new LabelClass { Id = 0, Name = "yes" },
                new LabelClass { Id = 1, Name = "01" },
                new LabelClass { Id = 2, Name = "null" },
            },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.25, Y = 0.25, Width = 0.5, Height = 0.5 },
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        var yaml = fs.File.ReadAllText(fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Contains("0: \"yes\"", yaml, StringComparison.Ordinal);
        Assert.Contains("1: \"01\"", yaml, StringComparison.Ordinal);
        Assert.Contains("2: \"null\"", yaml, StringComparison.Ordinal);

        var (reimported, validation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Empty(validation.Warnings);
        Assert.Equal(new[] { "yes", "01", "null" }, reimported.Classes.Select(c => c.Name).ToArray());
    }

    [Fact]
    public void Export_disambiguates_duplicate_filenames_across_folders()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var firstPath = InMemoryFileSystem.PreparePath(fs, "dirA", "001.png");
        var secondPath = InMemoryFileSystem.PreparePath(fs, "dirB", "001.png");
        var firstBytes = TinyPng.Concat(new byte[] { 1 }).ToArray();
        var secondBytes = TinyPng.Concat(new byte[] { 2 }).ToArray();
        fs.File.WriteAllBytes(firstPath, firstBytes);
        fs.File.WriteAllBytes(secondPath, secondBytes);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" }, new LabelClass { Id = 1, Name = "dog" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = firstPath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
                        },
                    },
                },
                new ImageItem
                {
                    AbsolutePath = secondPath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 1,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.5, Y = 0.5, Width = 0.3, Height = 0.3 },
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        var detectImg1 = fs.Path.Combine(exportRoot, "detect", "images", "train", "001.png");
        var detectImg2 = fs.Path.Combine(exportRoot, "detect", "images", "train", "001_2.png");
        var detectLbl1 = fs.Path.Combine(exportRoot, "detect", "labels", "train", "001.txt");
        var detectLbl2 = fs.Path.Combine(exportRoot, "detect", "labels", "train", "001_2.txt");

        Assert.Equal(firstBytes, fs.File.ReadAllBytes(detectImg1));
        Assert.Equal(secondBytes, fs.File.ReadAllBytes(detectImg2));
        Assert.StartsWith("0 ", fs.File.ReadAllText(detectLbl1).Trim(), StringComparison.Ordinal);
        Assert.StartsWith("1 ", fs.File.ReadAllText(detectLbl2).Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public void Export_disambiguates_same_stem_with_different_extensions()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var pngPath = InMemoryFileSystem.PreparePath(fs, "imgs", "frame.png");
        var jpgPath = InMemoryFileSystem.PreparePath(fs, "imgs", "frame.jpg");
        fs.File.WriteAllBytes(pngPath, TinyPng);
        fs.File.WriteAllBytes(jpgPath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "a" }, new LabelClass { Id = 1, Name = "b" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = pngPath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
                        },
                    },
                },
                new ImageItem
                {
                    AbsolutePath = jpgPath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 1,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.4, Y = 0.4, Width = 0.2, Height = 0.2 },
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "detect", "images", "train", "frame.png")));
        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "detect", "images", "train", "frame_2.jpg")));
        Assert.StartsWith("0 ", fs.File.ReadAllText(fs.Path.Combine(exportRoot, "detect", "labels", "train", "frame.txt")).Trim(), StringComparison.Ordinal);
        Assert.StartsWith("1 ", fs.File.ReadAllText(fs.Path.Combine(exportRoot, "detect", "labels", "train", "frame_2.txt")).Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public void Export_refuses_when_detect_or_segment_already_exists_without_modifying_files()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var keptPath = InMemoryFileSystem.PreparePath(fs, "imgs", "kept.png");
        var removedPath = InMemoryFileSystem.PreparePath(fs, "imgs", "removed.png");
        var initialBytes = TinyPng.Concat(new byte[] { 10 }).ToArray();
        var updatedBytes = TinyPng.Concat(new byte[] { 20 }).ToArray();
        fs.File.WriteAllBytes(keptPath, initialBytes);
        fs.File.WriteAllBytes(removedPath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem { AbsolutePath = keptPath },
                new ImageItem { AbsolutePath = removedPath },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        project.Images.RemoveAt(1);
        fs.File.WriteAllBytes(keptPath, updatedBytes);

        var ex = Assert.Throws<ProjectValidationException>(() => YoloExporter.Export(fs, project, exportRoot));
        Assert.Contains("detect", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "detect", "images", "train", "removed.png")));
        Assert.True(fs.File.Exists(fs.Path.Combine(exportRoot, "segment", "images", "train", "removed.png")));
        Assert.Equal(initialBytes, fs.File.ReadAllBytes(fs.Path.Combine(exportRoot, "detect", "images", "train", "kept.png")));
        Assert.Equal(initialBytes, fs.File.ReadAllBytes(fs.Path.Combine(exportRoot, "segment", "images", "train", "kept.png")));
    }

    [Fact]
    public void Export_skips_missing_source_image_without_writing_orphan_label()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var missingPath = InMemoryFileSystem.UnderRoot(fs, "imgs", "ghost.png");
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = missingPath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot, skipMissingImages: true);

        Assert.Empty(fs.Directory.GetFiles(fs.Path.Combine(exportRoot, "detect", "images", "train")));
        Assert.Empty(fs.Directory.GetFiles(fs.Path.Combine(exportRoot, "detect", "labels", "train")));
        Assert.Empty(fs.Directory.GetFiles(fs.Path.Combine(exportRoot, "segment", "images", "train")));
        Assert.Empty(fs.Directory.GetFiles(fs.Path.Combine(exportRoot, "segment", "labels", "train")));
    }

    [Fact]
    public void Export_throws_validation_error_for_missing_image_by_default_without_modifying_output()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var missingPath = InMemoryFileSystem.UnderRoot(fs, "imgs", "ghost.png");
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");
        var existingOutput = InMemoryFileSystem.PreparePath(fs, "out", "detect", "images", "train", "keep.png");
        fs.File.WriteAllBytes(existingOutput, TinyPng);

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images = { new ImageItem { AbsolutePath = missingPath } },
        };

        var ex = Assert.Throws<ProjectValidationException>(() => YoloExporter.Export(fs, project, exportRoot));
        Assert.Contains("ghost.png", ex.Message, StringComparison.Ordinal);
        Assert.True(fs.File.Exists(existingOutput));
    }

    [Fact]
    public void Export_remaps_non_contiguous_class_ids_to_zero_based_indices_without_mutating_project()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "sparse.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes =
            {
                new LabelClass { Id = 2, Name = "bird" },
                new LabelClass { Id = 0, Name = "cat" },
            },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
                        },
                        new Annotation
                        {
                            ClassId = 2,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = new List<double> { 0.1, 0.1, 0.5, 0.1, 0.3, 0.6 },
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        var detectYaml = fs.File.ReadAllText(fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        var segmentYaml = fs.File.ReadAllText(fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Contains("0: \"cat\"", detectYaml, StringComparison.Ordinal);
        Assert.Contains("1: \"bird\"", detectYaml, StringComparison.Ordinal);
        Assert.DoesNotContain("2:", detectYaml, StringComparison.Ordinal);
        Assert.Contains("0: \"cat\"", segmentYaml, StringComparison.Ordinal);
        Assert.Contains("1: \"bird\"", segmentYaml, StringComparison.Ordinal);
        Assert.DoesNotContain("2:", segmentYaml, StringComparison.Ordinal);

        var detectLines = fs.File.ReadAllLines(fs.Path.Combine(exportRoot, "detect", "labels", "train", "sparse.txt"));
        var segmentLines = fs.File.ReadAllLines(fs.Path.Combine(exportRoot, "segment", "labels", "train", "sparse.txt"));
        Assert.Equal(2, detectLines.Length);
        Assert.StartsWith("0 ", detectLines[0], StringComparison.Ordinal);
        Assert.StartsWith("1 ", detectLines[1], StringComparison.Ordinal);
        Assert.Equal(2, segmentLines.Length);
        Assert.StartsWith("0 ", segmentLines[0], StringComparison.Ordinal);
        Assert.StartsWith("1 ", segmentLines[1], StringComparison.Ordinal);

        var (reimportedDetect, detectValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Empty(detectValidation.Warnings);
        Assert.Equal(new[] { (0, "cat"), (1, "bird") }, reimportedDetect.Classes.Select(c => (c.Id, c.Name)).ToArray());
        Assert.Equal(new[] { 0, 1 }, reimportedDetect.Images[0].Annotations.Select(a => a.ClassId).ToArray());

        var (reimportedSegment, segmentValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Empty(segmentValidation.Warnings);
        Assert.Equal(new[] { (0, "cat"), (1, "bird") }, reimportedSegment.Classes.Select(c => (c.Id, c.Name)).ToArray());
        Assert.Equal(new[] { 0, 1 }, reimportedSegment.Images[0].Annotations.Select(a => a.ClassId).ToArray());

        Assert.Equal(new[] { 2, 0 }, project.Classes.Select(c => c.Id).ToArray());
        Assert.Equal(new[] { 0, 2 }, project.Images[0].Annotations.Select(a => a.ClassId).ToArray());
    }

    [Fact]
    public void Export_remaps_non_zero_starting_class_ids()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "offset.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes =
            {
                new LabelClass { Id = 3, Name = "alpha" },
                new LabelClass { Id = 7, Name = "beta" },
            },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 7,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.3, Height = 0.3 },
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        var yaml = fs.File.ReadAllText(fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Contains("0: \"alpha\"", yaml, StringComparison.Ordinal);
        Assert.Contains("1: \"beta\"", yaml, StringComparison.Ordinal);
        var label = fs.File.ReadAllText(fs.Path.Combine(exportRoot, "detect", "labels", "train", "offset.txt")).Trim();
        Assert.StartsWith("1 ", label, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_fails_before_modifying_output_when_annotation_has_unknown_class_id()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");
        var existingFile = InMemoryFileSystem.PreparePath(fs, "out", "detect", "images", "train", "existing.png");
        fs.File.WriteAllBytes(existingFile, TinyPng);

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 99,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
                        },
                    },
                },
            },
        };

        var ex = Assert.Throws<ProjectValidationException>(() => YoloExporter.Export(fs, project, exportRoot));
        Assert.Contains("99", ex.Message, StringComparison.Ordinal);
        Assert.True(fs.File.Exists(existingFile));
    }

    [Fact]
    public void Export_omits_odd_length_polygon_from_detect_and_segment()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "odd.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = [0.1, 0.1, 0.5, 0.1, 0.3, 0.6, 0.2],
                        },
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.4, Height = 0.4 },
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        var detectLines = fs.File.ReadAllLines(fs.Path.Combine(exportRoot, "detect", "labels", "train", "odd.txt"));
        var segmentLines = fs.File.ReadAllLines(fs.Path.Combine(exportRoot, "segment", "labels", "train", "odd.txt"));
        Assert.Single(detectLines);
        Assert.Single(segmentLines);

        var (reimportedDetect, detectValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Empty(detectValidation.Warnings);
        Assert.Single(reimportedDetect.Images[0].Annotations);

        var (reimportedSegment, segmentValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Empty(segmentValidation.Warnings);
        Assert.Single(reimportedSegment.Images[0].Annotations);
    }

    [Fact]
    public void Export_omits_polygon_with_non_finite_out_of_bounds_or_zero_area_coordinates()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "bad-poly.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = [0.1, 0.1, double.NaN, 0.1, 0.3, 0.6],
                        },
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = [0.1, 0.1, double.PositiveInfinity, 0.1, 0.3, 0.6],
                        },
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = [-0.1, 0.1, 0.5, 0.1, 0.3, 0.6],
                        },
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = [0.1, 0.1, 1.1, 0.1, 0.3, 0.6],
                        },
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = [0.0, 0.0, 0.5, 0.5, 1.0, 1.0],
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        Assert.Equal(string.Empty, fs.File.ReadAllText(fs.Path.Combine(exportRoot, "detect", "labels", "train", "bad-poly.txt")).Trim());
        Assert.Equal(string.Empty, fs.File.ReadAllText(fs.Path.Combine(exportRoot, "segment", "labels", "train", "bad-poly.txt")).Trim());

        var (_, detectValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Empty(detectValidation.Warnings);
        var (_, segmentValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Empty(segmentValidation.Warnings);
    }

    [Fact]
    public void Export_omits_invalid_boxes_and_keeps_valid_edge_touching_box()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "boxes.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = double.NaN, Y = 0.1, Width = 0.2, Height = 0.2 } },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = double.PositiveInfinity, Height = 0.2 } },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = -0.1, Y = 0.1, Width = 0.2, Height = 0.2 } },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 0.1, Y = -0.01, Width = 0.2, Height = 0.2 } },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.0, Height = 0.2 } },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = -0.1 } },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 0.8, Y = 0.1, Width = 0.3, Height = 0.2 } },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 0.1, Y = 0.8, Width = 0.2, Height = 0.3 } },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 1.0, Y = 0.2, Width = 1e-12, Height = 0.2 } },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 0.25, Y = 0.5, Width = 0.75 + 1e-15, Height = 0.5 } },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        var detectLines = fs.File.ReadAllLines(fs.Path.Combine(exportRoot, "detect", "labels", "train", "boxes.txt"));
        var segmentLines = fs.File.ReadAllLines(fs.Path.Combine(exportRoot, "segment", "labels", "train", "boxes.txt"));
        Assert.Single(detectLines);
        Assert.Single(segmentLines);

        var (reimportedDetect, detectValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Empty(detectValidation.Warnings);
        var detectAnn = Assert.Single(reimportedDetect.Images[0].Annotations);
        Assert.Equal(0.25, detectAnn.Box!.X, 4);
        Assert.Equal(0.75, detectAnn.Box.Width, 4);

        var (reimportedSegment, segmentValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Empty(segmentValidation.Warnings);
        Assert.Single(reimportedSegment.Images[0].Annotations);
    }

    [Fact]
    public void Export_omits_narrow_polygon_that_collapses_under_six_decimal_rounding()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "narrow-poly.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var narrowTriangle = new List<double> { 0.5, 0.0, 0.5000004, 0.0, 0.5, 1.0 };
        Assert.True(YoloFormat.ComputePolygonArea(narrowTriangle) >= YoloFormat.MinPolygonArea);

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = narrowTriangle,
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        Assert.Equal(string.Empty, fs.File.ReadAllText(fs.Path.Combine(exportRoot, "detect", "labels", "train", "narrow-poly.txt")).Trim());
        Assert.Equal(string.Empty, fs.File.ReadAllText(fs.Path.Combine(exportRoot, "segment", "labels", "train", "narrow-poly.txt")).Trim());

        var (reimportedDetect, detectValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Empty(detectValidation.Warnings);
        Assert.Empty(reimportedDetect.Images[0].Annotations);

        var (reimportedSegment, segmentValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Empty(segmentValidation.Warnings);
        Assert.Empty(reimportedSegment.Images[0].Annotations);
    }

    [Fact]
    public void Export_omits_narrow_box_that_collapses_under_six_decimal_rounding()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "narrow-box.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.5, Y = 0.0, Width = 4e-7, Height = 1.0 },
                        },
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 1e-5, Height = 1e-5 },
                        },
                    },
                },
            },
        };

        YoloExporter.Export(fs, project, exportRoot);

        var detectLines = fs.File.ReadAllLines(fs.Path.Combine(exportRoot, "detect", "labels", "train", "narrow-box.txt"));
        var segmentLines = fs.File.ReadAllLines(fs.Path.Combine(exportRoot, "segment", "labels", "train", "narrow-box.txt"));
        Assert.Single(detectLines);
        Assert.Empty(segmentLines);

        var (reimportedDetect, detectValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Empty(detectValidation.Warnings);
        Assert.Single(reimportedDetect.Images[0].Annotations);

        var (reimportedSegment, segmentValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Empty(segmentValidation.Warnings);
        Assert.Empty(reimportedSegment.Images[0].Annotations);
    }

    [Fact]
    public void Export_fails_before_modifying_output_when_classes_empty()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");
        var existingFile = InMemoryFileSystem.PreparePath(fs, "out", "detect", "images", "train", "existing.png");
        fs.File.WriteAllBytes(existingFile, TinyPng);

        var project = new AnnotationProject
        {
            Classes = [],
            Images = [new ImageItem { AbsolutePath = imagePath }],
        };

        var ex = Assert.Throws<ProjectValidationException>(() => YoloExporter.Export(fs, project, exportRoot));
        Assert.Contains("at least one class", ex.Message, StringComparison.Ordinal);
        Assert.True(fs.File.Exists(existingFile));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Export_fails_before_modifying_output_when_class_name_is_null_or_whitespace(string? invalidName)
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");
        var existingFile = InMemoryFileSystem.PreparePath(fs, "out", "detect", "images", "train", "existing.png");
        fs.File.WriteAllBytes(existingFile, TinyPng);

        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = invalidName! }],
            Images = [new ImageItem { AbsolutePath = imagePath }],
        };

        var ex = Assert.Throws<ProjectValidationException>(() => YoloExporter.Export(fs, project, exportRoot));
        Assert.Contains("empty name", ex.Message, StringComparison.Ordinal);
        Assert.True(fs.File.Exists(existingFile));
    }

    [Fact]
    public void Export_fails_before_modifying_output_when_class_is_null_or_has_negative_id()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");
        var existingFile = InMemoryFileSystem.PreparePath(fs, "out", "detect", "images", "train", "existing.png");
        fs.File.WriteAllBytes(existingFile, TinyPng);

        var project = new AnnotationProject
        {
            Classes = [null!, new LabelClass { Id = -1, Name = "bad" }],
            Images = [new ImageItem { AbsolutePath = imagePath }],
        };

        var ex = Assert.Throws<ProjectValidationException>(() => YoloExporter.Export(fs, project, exportRoot));
        Assert.Contains("classes[0] is null", ex.Message, StringComparison.Ordinal);
        Assert.Contains("non-negative", ex.Message, StringComparison.Ordinal);
        Assert.True(fs.File.Exists(existingFile));
    }

    [Fact]
    public void PolygonToBoundingBox_returns_empty_box_for_odd_coordinate_count()
    {
        var box = YoloFormat.PolygonToBoundingBox([0.1, 0.2, 0.4, 0.5, 0.6]);
        Assert.Equal(0.0, box.Width);
        Assert.Equal(0.0, box.Height);
    }

    [Fact]
    public void TryFormat_rejects_negative_class_id_and_normalizes_negative_zero()
    {
        Assert.False(YoloFormat.TryFormatDetectLine(-1, new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 }, out _));
        Assert.False(YoloFormat.TryFormatSegmentLine(-1, [0.1, 0.1, 0.5, 0.1, 0.3, 0.6], out _));

        Assert.True(YoloFormat.TryFormatSegmentLine(0, [0.0, 0.0, 0.5, 0.0, 0.5, 0.5], out var segLine));
        Assert.DoesNotContain("-0", segLine, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_cleans_up_partial_output_when_io_error_occurs_mid_export()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");

        var hookedFileSystem = new HookedFileSystem(
            fs,
            onWriteAllText: path =>
            {
                if (path.Contains("segment", StringComparison.Ordinal) && path.EndsWith("data.yaml", StringComparison.Ordinal))
                {
                    throw new IOException("Simulated disk full");
                }
            });

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
                        },
                    },
                },
            },
        };

        var ex = Assert.Throws<IOException>(() => YoloExporter.Export(hookedFileSystem, project, exportRoot));
        Assert.Equal("Simulated disk full", ex.Message);
        Assert.False(fs.Directory.Exists(fs.Path.Combine(exportRoot, "detect")));
        Assert.False(fs.Directory.Exists(fs.Path.Combine(exportRoot, "segment")));
    }

    [Fact]
    public void Export_fails_before_modifying_output_when_annotation_structure_is_corrupt()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "sample.png");
        fs.File.WriteAllBytes(imagePath, TinyPng);
        var exportRoot = InMemoryFileSystem.PreparePath(fs, "out");
        var existingFile = InMemoryFileSystem.PreparePath(fs, "out", "detect", "images", "train", "existing.png");
        fs.File.WriteAllBytes(existingFile, TinyPng);

        var project = new AnnotationProject
        {
            Classes = { new LabelClass { Id = 0, Name = "cat" } },
            Images =
            {
                new ImageItem
                {
                    AbsolutePath = imagePath,
                    Annotations =
                    {
                        null!,
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Box, Box = null },
                        new Annotation { ClassId = 0, Kind = AnnotationKind.Polygon, PolygonPoints = null! },
                        new Annotation { ClassId = 0, Kind = (AnnotationKind)99 },
                    },
                },
            },
        };

        var ex = Assert.Throws<ProjectValidationException>(() => YoloExporter.Export(fs, project, exportRoot));
        Assert.Contains("entry is null", ex.Message, StringComparison.Ordinal);
        Assert.Contains("box is missing", ex.Message, StringComparison.Ordinal);
        Assert.Contains("missing polygonPoints array", ex.Message, StringComparison.Ordinal);
        Assert.Contains("unknown kind", ex.Message, StringComparison.Ordinal);
        Assert.True(fs.File.Exists(existingFile));
    }

    [Fact]
    public void FindMissingImages_throws_validation_error_when_images_null_or_contains_null()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;

        var nullImagesProject = new AnnotationProject { Images = null! };
        var ex1 = Assert.Throws<ProjectValidationException>(() => YoloExporter.FindMissingImages(fs, nullImagesProject));
        Assert.Contains("Missing images array", ex1.Message, StringComparison.Ordinal);

        var nullItemProject = new AnnotationProject { Images = [null!] };
        var ex2 = Assert.Throws<ProjectValidationException>(() => YoloExporter.FindMissingImages(fs, nullItemProject));
        Assert.Contains("image[0] is null", ex2.Message, StringComparison.Ordinal);
    }
}
