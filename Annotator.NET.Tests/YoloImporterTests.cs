// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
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
}
