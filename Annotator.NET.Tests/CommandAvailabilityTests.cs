// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions.TestingHelpers;
using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Models;
using Annotator.NET.ViewModels;
using Avalonia.Headless.XUnit;
using Xunit;

public class CommandAvailabilityTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [Fact]
    public void Fresh_session_disables_save_export_and_delete_annotation()
    {
        using var vm = new MainViewModel(InMemoryFileSystem.Create());

        Assert.False(vm.SaveProjectCommand.CanExecute(null));
        Assert.True(vm.SaveProjectAsCommand.CanExecute(null));
        Assert.False(vm.ExportYoloCommand.CanExecute(null));
        Assert.False(vm.DeleteSelectedAnnotationCommand.CanExecute(null));
        Assert.False(vm.SaveClassesCommand.CanExecute(null));
        Assert.True(vm.LoadClassesCommand.CanExecute(null));
        Assert.False(vm.HasCurrentImage);

        vm.AllowImageSwitch = () => false;
        vm.RefreshImageSwitchLock();
        Assert.False(vm.SaveProjectAsCommand.CanExecute(null));
    }

    [Fact]
    public void Adding_class_marks_dirty_and_enables_save()
    {
        using var vm = new MainViewModel(InMemoryFileSystem.Create());
        vm.AddClassCommand.Execute(null);

        Assert.True(vm.IsDirty);
        Assert.True(vm.SaveProjectCommand.CanExecute(null));
        Assert.True(vm.SaveClassesCommand.CanExecute(null));
        Assert.True(vm.EditClassesCommand.CanExecute(null));
    }

    [Fact]
    public void Export_classes_stays_enabled_when_project_is_clean()
    {
        using var vm = new MainViewModel(InMemoryFileSystem.Create());
        vm.AddClassCommand.Execute(null);
        vm.MarkProjectClean();

        Assert.False(vm.IsDirty);
        Assert.True(vm.SaveClassesCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Images_enable_export_and_selection_gates_delete()
    {
        using var scope = new TestFileSystemScope();
        var path = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { path });
        await vm.WaitForImageLoadAsync();

        Assert.True(vm.ExportYoloCommand.CanExecute(null));
        Assert.True(vm.HasCurrentImage);
        Assert.False(vm.DeleteSelectedAnnotationCommand.CanExecute(null));

        var ann = new Annotation { Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 } };
        vm.SelectedRow!.Item.Annotations.Add(ann);
        vm.SelectAnnotation(ann);
        Assert.True(vm.DeleteSelectedAnnotationCommand.CanExecute(null));

        vm.SelectedRow = null;
        await vm.WaitForImageLoadAsync();
        Assert.False(vm.DeleteSelectedAnnotationCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Import_classes_disabled_while_annotations_exist()
    {
        using var scope = new TestFileSystemScope();
        var path = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService { ConfirmResult = true });
        vm.AddClassCommand.Execute(null);
        vm.AddImages(new[] { path });
        await vm.WaitForImageLoadAsync();
        Assert.True(vm.LoadClassesCommand.CanExecute(null));

        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        });
        Assert.False(vm.LoadClassesCommand.CanExecute(null));
        Assert.True(vm.SaveClassesCommand.CanExecute(null));

        vm.SelectAnnotation(vm.SelectedRow!.Item.Annotations[0]);
        await vm.DeleteSelectedAnnotationCommand.ExecuteAsync(null);

        Assert.Empty(vm.SelectedRow.Item.Annotations);
        Assert.True(vm.LoadClassesCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Save_to_known_path_clears_dirty_but_keeps_export_enabled()
    {
        using var scope = new TestFileSystemScope();
        var path = WriteFakePng(scope.FileSystem);
        var projectPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "projects", $"cmd-avail-{Guid.NewGuid():N}.annotator.json");
        using var vm = new MainViewModel(scope.FileSystem);
        var dialogs = new StubFileDialogService();
        vm.AttachServices(dialogs, new StubUserInteractionService());
        vm.AddImages(new[] { path });
        await vm.WaitForImageLoadAsync();
        vm.ProjectFilePath = projectPath;

        await vm.SaveProjectCommand.ExecuteAsync(null);

        Assert.False(vm.IsDirty);
        Assert.True(vm.ExportYoloCommand.CanExecute(null));
        Assert.True(scope.FileSystem.File.Exists(projectPath));
    }

    [AvaloniaFact]
    public async Task Remove_image_disabled_without_selection_and_requires_confirm()
    {
        using var scope = new TestFileSystemScope();
        using var vm = new MainViewModel(scope.FileSystem);
        Assert.False(vm.RemoveSelectedImageCommand.CanExecute(null));

        var path = WriteFakePng(scope.FileSystem);
        vm.AddImages(new[] { path });
        await vm.WaitForImageLoadAsync();
        Assert.True(vm.RemoveSelectedImageCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Remove_image_cancel_keeps_list()
    {
        using var scope = new TestFileSystemScope();
        var path = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService { ConfirmResult = false });
        vm.AddImages(new[] { path });
        await vm.WaitForImageLoadAsync();

        await vm.RemoveSelectedImageCommand.ExecuteAsync(null);

        Assert.Single(vm.ImageRows);
    }

    [AvaloniaFact]
    public async Task Remove_image_confirmed_empties_project_and_marks_dirty()
    {
        using var scope = new TestFileSystemScope();
        var path = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService { ConfirmResult = true });
        vm.AddImages(new[] { path });
        await vm.WaitForImageLoadAsync();
        vm.MarkProjectClean();

        await vm.RemoveSelectedImageCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();

        Assert.Empty(vm.ImageRows);
        Assert.False(vm.ExportYoloCommand.CanExecute(null));
        Assert.True(vm.IsDirty);
        Assert.False(vm.RemoveSelectedImageCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Previous_next_disabled_with_single_image()
    {
        using var scope = new TestFileSystemScope();
        var path = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { path });
        await vm.WaitForImageLoadAsync();

        Assert.False(vm.PreviousImageCommand.CanExecute(null));
        Assert.False(vm.NextImageCommand.CanExecute(null));
    }

    private static string WriteFakePng(MockFileSystem fs)
    {
        var path = InMemoryFileSystem.PreparePath(fs, "images", $"annotator-test-{Guid.NewGuid():N}.png");
        fs.File.WriteAllBytes(path, TinyPng);
        return path;
    }
}
