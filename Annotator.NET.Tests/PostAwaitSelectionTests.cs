// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions.TestingHelpers;
using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Annotator.NET.ViewModels;
using Avalonia.Headless.XUnit;
using Xunit;

public class PostAwaitSelectionTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task Remove_image_confirmed_removes_captured_row_when_selection_changes_during_dialog()
    {
        using var scope = new TestFileSystemScope();
        var firstPath = WriteFakePng(scope.FileSystem);
        var secondPath = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        var ui = new StubUserInteractionService { ConfirmResult = true };
        vm.AttachServices(new StubFileDialogService(), ui);
        vm.AddImages(new[] { firstPath, secondPath });
        await vm.WaitForImageLoadAsync();

        var firstRow = vm.ImageRows[0];
        var secondRow = vm.ImageRows[1];
        vm.SelectedRow = firstRow;
        ui.BeforeConfirmAsync = () =>
        {
            vm.SelectedRow = secondRow;
            return Task.CompletedTask;
        };

        await vm.RemoveSelectedImageCommand.ExecuteAsync(null);

        Assert.Single(vm.ImageRows);
        Assert.Equal(secondPath, vm.ImageRows[0].Item.AbsolutePath);
        Assert.Equal(secondPath, vm.SelectedRow!.Item.AbsolutePath);
    }

    [AvaloniaFact]
    public async Task Remove_image_confirmed_no_ops_when_row_removed_during_dialog()
    {
        using var scope = new TestFileSystemScope();
        var path = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        var ui = new StubUserInteractionService { ConfirmResult = true };
        vm.AttachServices(new StubFileDialogService(), ui);
        vm.AddImages(new[] { path });
        await vm.WaitForImageLoadAsync();

        ui.BeforeConfirmAsync = () =>
        {
            var row = vm.ImageRows[0];
            vm.Project.Images.Remove(row.Item);
            vm.ImageRows.Remove(row);
            vm.SelectedRow = null;
            return Task.CompletedTask;
        };

        await vm.RemoveSelectedImageCommand.ExecuteAsync(null);

        Assert.Empty(vm.ImageRows);
        Assert.Null(vm.SelectedRow);
    }

    [AvaloniaFact]
    public async Task Delete_annotation_confirmed_removes_captured_annotation_when_selection_changes_during_dialog()
    {
        using var scope = new TestFileSystemScope();
        var path = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        var ui = new StubUserInteractionService { ConfirmResult = true };
        vm.AttachServices(new StubFileDialogService(), ui);
        vm.AddImages(new[] { path });
        await vm.WaitForImageLoadAsync();

        var first = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        };
        var second = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.5, Y = 0.5, Width = 0.2, Height = 0.2 },
        };
        vm.SelectedRow!.Item.Annotations.Add(first);
        vm.SelectedRow.Item.Annotations.Add(second);
        vm.SelectAnnotation(first);

        ui.BeforeConfirmAsync = () =>
        {
            vm.SelectAnnotation(second);
            return Task.CompletedTask;
        };

        await vm.DeleteSelectedAnnotationCommand.ExecuteAsync(null);

        Assert.Single(vm.SelectedRow!.Item.Annotations);
        Assert.Same(second, vm.SelectedRow.Item.Annotations[0]);
        Assert.Null(vm.SelectedAnnotation);
    }

    [AvaloniaFact]
    public async Task Load_classes_skips_apply_when_annotations_added_before_import_choice()
    {
        using var scope = new TestFileSystemScope();
        var classesPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "import.annotator-classes.json");
        ClassStore.Save(
            scope.FileSystem,
            [
                new LabelClass { Id = 3, Name = "imported", ColorArgb = "#FF112233" },
            ],
            classesPath);

        var imagePath = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        var ui = new StubUserInteractionService { ClassImportResult = ClassImportChoice.Replace };
        vm.AttachServices(new StubFileDialogService { LoadClassesPath = classesPath }, ui);
        vm.AddClassCommand.Execute(null);
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();

        var originalClassName = vm.Classes[0].Name;
        ui.BeforeConfirmClassImportAsync = () =>
        {
            vm.CommitAnnotation(new Annotation
            {
                Kind = AnnotationKind.Box,
                Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
            });
            return Task.CompletedTask;
        };

        await vm.LoadClassesCommand.ExecuteAsync(null);

        Assert.Single(vm.Classes);
        Assert.Equal(originalClassName, vm.Classes[0].Name);
        Assert.NotEqual("imported", vm.Classes[0].Name);
    }

    private static string WriteFakePng(MockFileSystem fs)
    {
        var path = InMemoryFileSystem.PreparePath(fs, "images", $"post-await-{Guid.NewGuid():N}.png");
        fs.File.WriteAllBytes(path, TinyPng);
        return path;
    }
}
