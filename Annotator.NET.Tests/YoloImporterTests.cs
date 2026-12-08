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
        using var scope = new TestFileSystemScope();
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
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yaml }, ui);

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(0, ui.ShowValidationCallCount);
        Assert.Equal(2, vm.ImageRows.Count);
        Assert.Single(vm.Classes);
        Assert.Equal("cat", vm.Classes[0].Name);
    }

    [AvaloniaFact]
    public async Task Invalid_yaml_shows_error_and_preserves_existing_project()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var yaml = InMemoryFileSystem.PreparePath(fs, "bad", "data.yaml");
        fs.File.WriteAllText(yaml, ":\n  - [unclosed");

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yaml }, ui);
        vm.AddClassCommand.Execute(null);
        vm.ProjectFilePath = "/kept/session.annotator.json";

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Single(vm.Classes);
        Assert.Equal("/kept/session.annotator.json", vm.ProjectFilePath);
        Assert.Equal("YOLO import failed", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Corrupt_label_line_is_skipped_with_warning_while_valid_lines_import()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "ok.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var lbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "ok.txt");
        fs.File.WriteAllText(lbl, "0 0.5 0.5 0.4 0.4\n0 NaN 0.5 0.2 0.2\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  - cat\n");

        var ui = new StubUserInteractionService();
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { DataYamlPath = yaml }, ui);
        vm.AddClassCommand.Execute(null);
        vm.ProjectFilePath = "/kept/session.annotator.json";

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Equal(1, ui.ShowValidationCallCount);
        Assert.Equal("Import YOLO — warnings", ui.LastTitle);
        Assert.NotNull(ui.LastValidationResult);
        Assert.True(ui.LastValidationResult!.IsValid);
        Assert.Contains(ui.LastValidationResult.Warnings, w => w.Contains("ok.txt, line 2", StringComparison.Ordinal));
        Assert.Single(vm.ImageRows);
        Assert.Single(vm.Project.Images[0].Annotations);
        Assert.Null(vm.ProjectFilePath);
        Assert.Equal("Imported 1 images with 1 warning(s).", vm.StatusText);
    }

    [Fact]
    public void Missing_names_fails_immediately()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\n");

        var ex = Assert.Throws<ProjectValidationException>(() => YoloImporter.ImportFromDataYaml(fs, yaml));
        Assert.Contains("names", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_class_id_in_label_skips_line_and_records_warning()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var lbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "a.txt");
        fs.File.WriteAllText(lbl, "3 0.5 0.5 0.2 0.2\n0 0.5 0.5 0.2 0.2\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.True(validation.IsValid);
        var warning = Assert.Single(validation.Warnings);
        Assert.Contains("a.txt, line 1", warning, StringComparison.Ordinal);
        Assert.Contains("3", warning, StringComparison.Ordinal);
        var importedImg = Assert.Single(project.Images);
        var ann = Assert.Single(importedImg.Annotations);
        Assert.Equal(0, ann.ClassId);
    }

    [Fact]
    public void Missing_image_in_split_list_is_skipped_with_warning()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "ok.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var listFile = InMemoryFileSystem.PreparePath(fs, "ds", "train.txt");
        fs.File.WriteAllText(listFile, "images/train/ok.png\nimages/train/missing.png\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: train.txt\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.True(validation.IsValid);
        var warning = Assert.Single(validation.Warnings);
        Assert.Contains("train.txt, line 2", warning, StringComparison.Ordinal);
        var importedImg = Assert.Single(project.Images);
        Assert.Equal("ok.png", importedImg.FileName);
    }

    [Fact]
    public void Out_of_bounds_box_is_skipped_with_warning()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var lbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "a.txt");
        fs.File.WriteAllText(lbl, "0 0.9 0.5 0.4 0.4\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.True(validation.IsValid);
        var warning = Assert.Single(validation.Warnings);
        Assert.Contains("a.txt, line 1", warning, StringComparison.Ordinal);
        var importedImg = Assert.Single(project.Images);
        Assert.Empty(importedImg.Annotations);
    }

    [Fact]
    public void Empty_dataset_fails_immediately()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        fs.Directory.CreateDirectory(InMemoryFileSystem.UnderRoot(fs, "ds", "images", "train"));
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nnames:\n  - cat\n");

        var ex = Assert.Throws<ProjectValidationException>(() => YoloImporter.ImportFromDataYaml(fs, yaml));
        Assert.Contains("No images", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_then_import_round_trip_preserves_classes_boxes_and_polygons()
    {
        using var scope = new TestFileSystemScope();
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
        YoloExporter.Export(fs, project, exportRoot);

        var (detectProject, detectValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "detect", "data.yaml"));
        Assert.Empty(detectValidation.Warnings);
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

        var (segmentProject, segmentValidation) = YoloImporter.ImportFromDataYaml(fs, fs.Path.Combine(exportRoot, "segment", "data.yaml"));
        Assert.Empty(segmentValidation.Warnings);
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
        using var scope = new TestFileSystemScope();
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

        var (imported, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);

        Assert.Equal(2, imported.Classes.Count);
        Assert.Equal("cat", imported.Classes[0].Name);
        Assert.Equal("dog", imported.Classes[1].Name);
        Assert.Equal(2, imported.Images.Count);
        var firstImg = Assert.Single(imported.Images, i => i.FileName == "first.png");
        var ann = Assert.Single(firstImg.Annotations);
        Assert.Equal(1, ann.ClassId);
        Assert.Equal(AnnotationKind.Box, ann.Kind);
    }

    [Fact]
    public void Import_replaces_last_images_segment_for_label_path()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "images", "sample.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var wrongLbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "images", "sample.txt");
        fs.File.WriteAllText(wrongLbl, "0 0.5 0.5 0.2 0.2\n");
        var expectedLbl = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "labels", "sample.txt");
        fs.File.WriteAllText(expectedLbl, "1 0.5 0.5 0.2 0.2\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train/images\nnames:\n  - cat\n  - dog\n");

        var (imported, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);

        var importedImg = Assert.Single(imported.Images);
        var ann = Assert.Single(importedImg.Annotations);
        Assert.Equal(1, ann.ClassId);
    }

    [Fact]
    public void LabelPathForImage_handles_rooted_path_when_GetRelativePath_is_rooted()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var scope = new TestFileSystemScope();
        var actual = YoloImporter.LabelPathForImage(
            scope.FileSystem,
            @"C:\ds",
            @"D:\ext\images\train\sample.png");

        Assert.Equal(@"D:\ext\labels\train\sample.txt", actual);
    }

    [Fact]
    public void Val_yaml_null_skips_val_split()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var trainImg = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(trainImg, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nval: null\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        var imported = Assert.Single(project.Images);
        Assert.Equal("a.png", imported.FileName);
    }

    [Fact]
    public void Val_empty_scalar_skips_val_split()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var trainImg = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(trainImg, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\nval:\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        Assert.Single(project.Images);
    }

    [Fact]
    public void Path_null_uses_yaml_directory()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var trainImg = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(trainImg, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: null\ntrain: images/train\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        Assert.Single(project.Images);
    }

    [Fact]
    public void Import_includes_test_split()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var trainImg = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "train.png");
        var testImg = InMemoryFileSystem.PreparePath(fs, "ds", "images", "test", "test.png");
        fs.File.WriteAllBytes(trainImg, TinyPng);
        fs.File.WriteAllBytes(testImg, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images/train\ntest: images/test\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        Assert.Equal(2, project.Images.Count);
        Assert.Contains(project.Images, i => i.FileName == "train.png");
        Assert.Contains(project.Images, i => i.FileName == "test.png");
    }

    [Fact]
    public void Nested_split_folder_finds_images()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var nestedImg = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "nested", "a.png");
        fs.File.WriteAllBytes(nestedImg, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: images\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        var imported = Assert.Single(project.Images);
        Assert.Equal("a.png", imported.FileName);
    }

    [Fact]
    public void Nested_split_sequence_fails_with_clear_error()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var trainImg = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(trainImg, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(
            yaml,
            "path: .\ntrain:\n  - images/train\n  - [images/train]\nnames:\n  - cat\n");

        var ex = Assert.Throws<ProjectValidationException>(() => YoloImporter.ImportFromDataYaml(fs, yaml));
        Assert.Contains("list entries must be paths", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Cyclic_split_sequence_alias_fails_with_clear_error()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var trainImg = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(trainImg, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: &split\n  - *split\nnames:\n  - cat\n");

        var ex = Assert.Throws<ProjectValidationException>(() => YoloImporter.ImportFromDataYaml(fs, yaml));
        Assert.Contains("list entries must be paths", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Txt_split_in_subdirectory_resolves_entries_relative_to_txt_parent_dir()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img1 = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        var img2 = InMemoryFileSystem.PreparePath(fs, "ds", "splits", "local.png");
        fs.File.WriteAllBytes(img1, TinyPng);
        fs.File.WriteAllBytes(img2, TinyPng);
        var lbl1 = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "a.txt");
        fs.File.WriteAllText(lbl1, "0 0.5 0.5 0.2 0.2\n");
        var lbl2 = InMemoryFileSystem.PreparePath(fs, "ds", "splits", "local.txt");
        fs.File.WriteAllText(lbl2, "1 0.5 0.5 0.2 0.2\n");
        var listFile = InMemoryFileSystem.PreparePath(fs, "ds", "splits", "train.txt");
        fs.File.WriteAllText(listFile, "../images/train/a.png\n./local.png\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: splits/train.txt\nnames:\n  - cat\n  - dog\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        Assert.Equal(2, project.Images.Count);
        var first = Assert.Single(project.Images, i => i.FileName == "a.png");
        Assert.Equal(0, Assert.Single(first.Annotations).ClassId);
        var second = Assert.Single(project.Images, i => i.FileName == "local.png");
        Assert.Equal(1, Assert.Single(second.Annotations).ClassId);
    }

    [Fact]
    public void Txt_split_in_subdirectory_falls_back_to_dataset_root()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var lbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "a.txt");
        fs.File.WriteAllText(lbl, "0 0.5 0.5 0.2 0.2\n");
        var listFile = InMemoryFileSystem.PreparePath(fs, "ds", "splits", "train.txt");
        fs.File.WriteAllText(listFile, "images/train/a.png\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: splits/train.txt\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        var imported = Assert.Single(project.Images);
        Assert.Equal("a.png", imported.FileName);
        Assert.Single(imported.Annotations);
    }

    [Fact]
    public void Windows_backslashes_in_yaml_and_txt_splits_import_on_all_platforms()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var trainImg = InMemoryFileSystem.PreparePath(fs, "outer", "sub", "ds", "images", "train", "a.png");
        var valImg = InMemoryFileSystem.PreparePath(fs, "outer", "sub", "ds", "images", "val", "b.png");
        fs.File.WriteAllBytes(trainImg, TinyPng);
        fs.File.WriteAllBytes(valImg, TinyPng);
        var trainLbl = InMemoryFileSystem.PreparePath(fs, "outer", "sub", "ds", "labels", "train", "a.txt");
        var valLbl = InMemoryFileSystem.PreparePath(fs, "outer", "sub", "ds", "labels", "val", "b.txt");
        fs.File.WriteAllText(trainLbl, "0 0.5 0.5 0.2 0.2\n");
        fs.File.WriteAllText(valLbl, "1 0.5 0.5 0.2 0.2\n");
        var valList = InMemoryFileSystem.PreparePath(fs, "outer", "sub", "ds", "splits", "val.txt");
        fs.File.WriteAllText(valList, "..\\images\\val\\b.png\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "outer", "data.yaml");
        fs.File.WriteAllText(yaml, "path: sub\\ds\ntrain: images\\train\nval: splits\\val.txt\nnames:\n  - cat\n  - dog\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        Assert.Equal(2, project.Images.Count);
        var first = Assert.Single(project.Images, i => i.FileName == "a.png");
        Assert.Equal(0, Assert.Single(first.Annotations).ClassId);
        var second = Assert.Single(project.Images, i => i.FileName == "b.png");
        Assert.Equal(1, Assert.Single(second.Annotations).ClassId);
    }

    [Fact]
    public void Dataset_root_ending_in_images_finds_sibling_labels_folder()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "images", "train", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var lbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "train", "a.txt");
        fs.File.WriteAllText(lbl, "0 0.5 0.5 0.3 0.3\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: images\ntrain: train\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        var imported = Assert.Single(project.Images);
        Assert.Single(imported.Annotations);
    }

    [Fact]
    public void Flat_dataset_imports_colocated_label_file()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var lbl = InMemoryFileSystem.PreparePath(fs, "ds", "a.txt");
        fs.File.WriteAllText(lbl, "0 0.5 0.5 0.3 0.3\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: .\nnames:\n  - cat\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        var imported = Assert.Single(project.Images);
        Assert.Single(imported.Annotations);
    }

    [Fact]
    public void Flat_dataset_prefers_labels_subfolder_when_present()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var img = InMemoryFileSystem.PreparePath(fs, "ds", "a.png");
        fs.File.WriteAllBytes(img, TinyPng);
        var colocatedLbl = InMemoryFileSystem.PreparePath(fs, "ds", "a.txt");
        fs.File.WriteAllText(colocatedLbl, "0 0.5 0.5 0.3 0.3\n");
        var subfolderLbl = InMemoryFileSystem.PreparePath(fs, "ds", "labels", "a.txt");
        fs.File.WriteAllText(subfolderLbl, "1 0.5 0.5 0.3 0.3\n");
        var yaml = InMemoryFileSystem.PreparePath(fs, "ds", "data.yaml");
        fs.File.WriteAllText(yaml, "path: .\ntrain: .\nnames:\n  - cat\n  - dog\n");

        var (project, validation) = YoloImporter.ImportFromDataYaml(fs, yaml);
        Assert.Empty(validation.Warnings);
        var imported = Assert.Single(project.Images);
        var ann = Assert.Single(imported.Annotations);
        Assert.Equal(1, ann.ClassId);
    }

    [Fact]
    public void LabelPathForImage_normalizes_result_with_GetFullPath()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var unnormalizedRoot = InMemoryFileSystem.UnderRoot(fs, "ds", "sub", "..");
        var unnormalizedImage = InMemoryFileSystem.UnderRoot(fs, "ds", "sub", "..", "images", "train", "sample.png");

        var actual = YoloImporter.LabelPathForImage(fs, unnormalizedRoot, unnormalizedImage);

        Assert.Equal(fs.Path.GetFullPath(actual), actual);
        Assert.DoesNotContain("..", actual, StringComparison.Ordinal);
        Assert.Equal(
            fs.Path.GetFullPath(InMemoryFileSystem.UnderRoot(fs, "ds", "labels", "train", "sample.txt")),
            actual);
    }
}
