// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Annotator.NET.ViewModels;
using Avalonia.Headless.XUnit;
using Xunit;

public class YoloImporterTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task Clean_import_succeeds_without_validation_popup()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "bg.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var lbl1 = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "a.txt");
        fs.File.WriteAllText(lbl1, "0 0.5 0.5 0.4 0.4\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  0: cat\n");

        var ui = new StubUserInteractionService();
        var vm = new MainViewModel();
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yaml }, ui);

        await vm.ImportYoloCommand.ExecuteAsync(null);

        Assert.Equal(0, ui.ShowValidationCallCount);
        Assert.Equal(2, vm.ImageRows.Count);
        Assert.Single(vm.Classes);
        Assert.Equal("cat", vm.Classes[0].Name);
    }

    [AvaloniaFact]
    public async Task Invalid_yaml_shows_error_and_preserves_existing_project()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var yaml = InMemoryFileSystem.PreparePath(fs, "bad", "data.yaml");
        fs.File.WriteAllText(yaml, ":\n  - [unclosed");

        var ui = new StubUserInteractionService();
        var vm = new MainViewModel();
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yaml }, ui);
        vm.AddClassCommand.Execute(null);
        vm.ProjectFilePath = "/kept/session.annotator.json";

        await vm.ImportYoloCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Single(vm.Classes);
        Assert.Equal("/kept/session.annotator.json", vm.ProjectFilePath);
        Assert.Equal("YOLO import failed", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task First_corrupt_label_line_fails_import_and_preserves_project_and_history()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "ok.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var lbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "ok.txt");
        fs.File.WriteAllText(lbl, "0 0.5 0.5 0.4 0.4\n0 NaN 0.5 0.2 0.2\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  - cat\n");

        var ui = new StubUserInteractionService();
        var vm = new MainViewModel();
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yaml }, ui);
        vm.AddClassCommand.Execute(null);
        vm.ProjectFilePath = "/kept/session.annotator.json";
        var canUndoBefore = vm.UndoCommand.CanExecute(null);

        await vm.ImportYoloCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.NotNull(ui.LastValidationResult);
        Assert.Contains(ui.LastValidationResult!.Errors, e => e.Contains("ok.txt, line 2", StringComparison.Ordinal));
        Assert.Empty(vm.ImageRows);
        Assert.Single(vm.Classes);
        Assert.Equal("/kept/session.annotator.json", vm.ProjectFilePath);
        Assert.Equal(canUndoBefore, vm.UndoCommand.CanExecute(null));
        Assert.Equal("YOLO import failed", vm.StatusText);
    }

    [Fact]
    public void Missing_names_fails_immediately()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\n");

        var ex = Assert.Throws<ProjectValidationException>(() => YoloImporter.ImportFromDataYaml(yaml));
        Assert.Contains("names", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_class_id_in_label_fails_with_file_and_line()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var lbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "a.txt");
        fs.File.WriteAllText(lbl, "3 0.5 0.5 0.2 0.2\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  - cat\n");

        var ex = Assert.Throws<ProjectValidationException>(() => YoloImporter.ImportFromDataYaml(yaml));
        Assert.Contains("a.txt, line 1", ex.Message, StringComparison.Ordinal);
        Assert.Contains("3", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_image_in_split_list_fails_immediately()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "ok.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var listFile = InMemoryFileSystem.PreparePath(fs, "ds", "train.txt");
        fs.File.WriteAllText(listFile, "images/train/ok.png\nimages/train/missing.png\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: train.txt\nnames:\n  - cat\n");

        var ex = Assert.Throws<ProjectValidationException>(() => YoloImporter.ImportFromDataYaml(yaml));
        Assert.Contains("train.txt, line 2", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Out_of_bounds_box_fails_immediately()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var lbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "a.txt");
        fs.File.WriteAllText(lbl, "0 0.9 0.5 0.4 0.4\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  - cat\n");

        var ex = Assert.Throws<ProjectValidationException>(() => YoloImporter.ImportFromDataYaml(yaml));
        Assert.Contains("a.txt, line 1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_dataset_fails_immediately()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        fs.Directory.CreateDirectory(InMemoryFileSystem.UnderRoot(fs, "ds", "images", "train"));
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  - cat\n");

        var ex = Assert.Throws<ProjectValidationException>(() => YoloImporter.ImportFromDataYaml(yaml));
        Assert.Contains("No images", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_then_import_round_trip_preserves_classes_boxes_and_polygons()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "src", "dir1", "frame.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "src", "dir2", "frame.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);

        var project = new AnnotationProject
        {
            Classes =
            [
                new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" },
                new LabelClass { Id = 1, Name = "dog", ColorArgb = "#FF81C784" },
            ],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = img1,
                    Annotations =
                    [
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
                        },
                    ],
                },
                new ImageItem
                {
                    AbsolutePath = img2,
                    Annotations =
                    [
                        new Annotation
                        {
                            ClassId = 1,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = [0.1, 0.1, 0.5, 0.1, 0.3, 0.6],
                        },
                    ],
                },
            ],
        };

        var exportRoot = InMemoryFileSystem.UnderRoot(fs, "out");
        YoloExporter.Export(project, exportRoot);

        var detectProject = YoloImporter.ImportFromDataYaml(fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Equal(2, detectProject.Classes.Count);
        Assert.Equal("cat", detectProject.Classes[0].Name);
        Assert.Equal("dog", detectProject.Classes[1].Name);
        Assert.Equal(2, detectProject.Images.Count);
        var detectBoxes = detectProject.Images.SelectMany(i => i.Annotations).ToList();
        Assert.Equal(2, detectBoxes.Count);
        var catBox = Assert.Single(detectBoxes, a => a.ClassId == 0);
        Assert.Equal(AnnotationKind.Box, catBox.Kind);
        Assert.Equal(0.1, catBox.Box!.X, 4);
        Assert.Equal(0.2, catBox.Box.Y, 4);
        Assert.Equal(0.3, catBox.Box.Width, 4);
        Assert.Equal(0.4, catBox.Box.Height, 4);

        var segmentProject = YoloImporter.ImportFromDataYaml(fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Equal(2, segmentProject.Classes.Count);
        Assert.Equal(2, segmentProject.Images.Count);
        var segmentAnns = segmentProject.Images.SelectMany(i => i.Annotations).ToList();
        var dogPoly = Assert.Single(segmentAnns, a => a.ClassId == 1);
        Assert.Equal(AnnotationKind.Polygon, dogPoly.Kind);
        Assert.Equal(6, dogPoly.PolygonPoints.Count);
        Assert.Equal(0.1, dogPoly.PolygonPoints[0], 4);
        Assert.Equal(0.6, dogPoly.PolygonPoints[5], 4);
    }

    [Fact]
    public void Import_supports_sequence_names_and_txt_split_image_list()
    {
        using var scope = new AppIoTestScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "first.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "second.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var lbl1 = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "first.txt");
        fs.File.WriteAllText(lbl1, "1 0.5 0.5 0.2 0.2\n");
        var listFile = InMemoryFileSystem.PreparePath(fs, "ds", "train.txt");
        fs.File.WriteAllText(listFile, "images/train/first.png\nimages/train/second.png\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: train.txt\nnames:\n  - cat\n  - dog\n");

        var imported = YoloImporter.ImportFromDataYaml(yaml);

        Assert.Equal(2, imported.Classes.Count);
        Assert.Equal("cat", imported.Classes[0].Name);
        Assert.Equal("dog", imported.Classes[1].Name);
        Assert.Equal(2, imported.Images.Count);
        var firstImg = Assert.Single(imported.Images, i => i.FileName == "first.png");
        var ann = Assert.Single(firstImg.Annotations);
        Assert.Equal(1, ann.ClassId);
        Assert.Equal(AnnotationKind.Box, ann.Kind);
    }
}
