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

public class UndoHistoryTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [Fact]
    public void Undo_and_redo_class_and_a_new_edit_clears_redo()
    {
        using var vm = new MainViewModel(InMemoryFileSystem.Create());
        Assert.False(vm.UndoCommand.CanExecute(null));
        Assert.False(vm.RedoCommand.CanExecute(null));

        vm.AddClassCommand.Execute(null);
        Assert.Single(vm.Classes);
        Assert.True(vm.IsDirty);
        Assert.True(vm.UndoCommand.CanExecute(null));

        vm.UndoCommand.Execute(null);
        Assert.Empty(vm.Classes);
        Assert.False(vm.IsDirty);
        Assert.False(vm.SaveProjectCommand.CanExecute(null));
        Assert.True(vm.RedoCommand.CanExecute(null));

        vm.RedoCommand.Execute(null);
        Assert.Single(vm.Classes);
        Assert.True(vm.IsDirty);

        vm.UndoCommand.Execute(null);
        vm.AddClassCommand.Execute(null);
        Assert.False(vm.RedoCommand.CanExecute(null));
        Assert.Single(vm.Classes);
    }

    [AvaloniaFact]
    public async Task Undo_back_to_saved_step_disables_save()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        var projectPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "projects", $"undo-{Guid.NewGuid():N}.annotator.json");
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService());
        vm.AddImages(new[] { imagePath });
        vm.ProjectFilePath = projectPath;

        await vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.False(vm.SaveProjectCommand.CanExecute(null));

        vm.AddClassCommand.Execute(null);
        Assert.True(vm.SaveProjectCommand.CanExecute(null));

        vm.UndoCommand.Execute(null);
        Assert.False(vm.SaveProjectCommand.CanExecute(null));
        Assert.True(vm.ExportYoloCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_undo_then_branching_edit_keeps_project_dirty_and_save_enabled()
    {
        using var scope = new TestFileSystemScope();
        var projectPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "branching.annotator.json");
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService());
        vm.ProjectFilePath = projectPath;

        vm.AddClassCommand.Execute(null);
        vm.AddClassCommand.Execute(null);
        await vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.False(vm.IsDirty);
        Assert.False(vm.SaveProjectCommand.CanExecute(null));

        vm.UndoCommand.Execute(null);
        Assert.True(vm.IsDirty);

        vm.AddClassCommand.Execute(null);
        Assert.True(vm.IsDirty);
        Assert.True(vm.SaveProjectCommand.CanExecute(null));
    }

    [Fact]
    public void History_trim_past_saved_step_keeps_project_dirty()
    {
        var project = new AnnotationProject();
        var history = new ProjectHistory(project);
        history.MarkProjectClean();
        Assert.False(history.IsProjectDirty);

        for (var i = 0; i < 105; i++)
        {
            history.BeginBatch();
            project.Classes.Add(new LabelClass { Id = i, Name = $"c{i}" });
            history.EndBatch(project);
        }

        Assert.True(history.IsProjectDirty);
    }

    [Fact]
    public void EndBatch_unwinds_depth_when_suppressed_and_ignores_unmatched_end()
    {
        var project = new AnnotationProject();
        var history = new ProjectHistory(project);

        history.IsSuppressed = true;
        Assert.False(history.EndBatch(project));
        history.IsSuppressed = false;

        history.BeginBatch();
        project.Classes.Add(new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" });
        history.IsSuppressed = true;
        Assert.False(history.EndBatch(project));
        history.IsSuppressed = false;
        Assert.False(history.CanUndo);

        history.BeginBatch();
        project.Classes.Add(new LabelClass { Id = 1, Name = "dog", ColorArgb = "#FFFF8A65" });
        Assert.True(history.EndBatch(project));
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void Undo_keeps_dirty_when_clean_step_is_rewritten_with_different_content()
    {
        var clean = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
        };

        var divergedHistory = new ProjectHistory(ProjectStore.Clone(clean));
        divergedHistory.MarkProjectClean();
        var divergedBefore = ProjectStore.Clone(clean);
        divergedBefore.Classes[0].Name = "kitty";
        var divergedAfter = ProjectStore.Clone(divergedBefore);
        divergedAfter.Classes[0].Name = "kitten";
        divergedHistory.CommitBeforeAndAfter(divergedBefore, divergedAfter);

        var undoneDiverged = divergedHistory.TryUndo();
        Assert.NotNull(undoneDiverged);
        Assert.Equal("kitty", undoneDiverged.Value.Project.Classes[0].Name);
        Assert.True(divergedHistory.IsProjectDirty);

        var matchingHistory = new ProjectHistory(ProjectStore.Clone(clean));
        matchingHistory.MarkProjectClean();
        var matchingBefore = ProjectStore.Clone(clean);
        var matchingAfter = ProjectStore.Clone(clean);
        matchingAfter.Classes[0].Name = "kitten";
        matchingHistory.CommitBeforeAndAfter(matchingBefore, matchingAfter);

        var undoneMatching = matchingHistory.TryUndo();
        Assert.NotNull(undoneMatching);
        Assert.Equal("cat", undoneMatching.Value.Project.Classes[0].Name);
        Assert.False(matchingHistory.IsProjectDirty);
    }

    [AvaloniaFact]
    public async Task Undo_restores_annotation_and_geometry()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();
        var ann = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
        };
        vm.CommitAnnotation(ann);
        Assert.Single(vm.SelectedRow!.Item.Annotations);

        vm.UndoCommand.Execute(null);
        Assert.Empty(vm.SelectedRow!.Item.Annotations);
        vm.RedoCommand.Execute(null);
        Assert.Single(vm.SelectedRow!.Item.Annotations);

        vm.BeginAnnotationEdit();
        vm.SelectedRow.Item.Annotations[0].Box!.X = 0.55;
        vm.CommitAnnotationEdit();
        vm.UndoCommand.Execute(null);
        Assert.InRange(vm.SelectedRow.Item.Annotations[0].Box!.X, 0.09, 0.11);
    }

    [AvaloniaFact]
    public async Task Undo_and_redo_added_images()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();
        Assert.Single(vm.ImageRows);
        Assert.NotEmpty(vm.Classes);

        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Empty(vm.ImageRows);
        Assert.Empty(vm.Classes);

        vm.RedoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Single(vm.ImageRows);
        Assert.NotEmpty(vm.Classes);
    }

    [AvaloniaFact]
    public async Task Undo_remove_image_restores_its_annotations()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService { ConfirmResult = true });
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();
        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
        });

        await vm.RemoveSelectedImageCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();
        Assert.Empty(vm.ImageRows);

        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Single(vm.ImageRows);
        Assert.Single(vm.SelectedRow!.Item.Annotations);
        Assert.InRange(vm.SelectedRow.Item.Annotations[0].Box!.X, 0.09, 0.11);
    }

    [AvaloniaFact]
    public async Task Undo_remove_selects_the_restored_image()
    {
        using var scope = new TestFileSystemScope();
        var first = WriteFakePng(scope.FileSystem);
        var second = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService { ConfirmResult = true });
        vm.AddImages(new[] { first });
        vm.AddImages(new[] { second });
        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();
        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
        });

        await vm.RemoveSelectedImageCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(first, vm.SelectedRow!.Item.AbsolutePath);

        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(second, vm.SelectedRow!.Item.AbsolutePath);
        Assert.Single(vm.SelectedRow.Item.Annotations);
    }

    [AvaloniaFact]
    public async Task Redo_added_image_selects_the_restored_image()
    {
        using var scope = new TestFileSystemScope();
        var first = WriteFakePng(scope.FileSystem);
        var second = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { first });
        vm.AddImages(new[] { second });
        await vm.WaitForImageLoadAsync();
        Assert.Equal(first, vm.SelectedRow!.Item.AbsolutePath);

        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(first, vm.SelectedRow!.Item.AbsolutePath);

        vm.RedoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(second, vm.SelectedRow!.Item.AbsolutePath);
    }

    [AvaloniaFact]
    public async Task Undo_and_redo_annotation_class_change()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();
        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
        });
        var originalClassId = vm.SelectedRow!.Item.Annotations[0].ClassId;
        vm.AddClassCommand.Execute(null);
        var newClassId = vm.SelectedClassId;
        Assert.NotEqual(originalClassId, newClassId);

        vm.ChangeAnnotationClass(vm.SelectedRow.Item.Annotations[0], newClassId);
        Assert.Equal(newClassId, vm.SelectedRow.Item.Annotations[0].ClassId);

        vm.UndoCommand.Execute(null);
        Assert.Equal(originalClassId, vm.SelectedRow.Item.Annotations[0].ClassId);

        vm.RedoCommand.Execute(null);
        Assert.Equal(newClassId, vm.SelectedRow.Item.Annotations[0].ClassId);
    }

    [AvaloniaFact]
    public async Task Undo_import_restores_images_annotations_and_project_path()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        var dataset = WriteTinyDataset(scope.FileSystem);
        var projectPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "projects", $"kept-{Guid.NewGuid():N}.annotator.json");
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { DataYamlPath = dataset }, new StubUserInteractionService());
        vm.ProjectFilePath = projectPath;
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();
        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.2, Height = 0.2 },
        });

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.ProjectFilePath);
        Assert.DoesNotContain(
            vm.ImageRows,
            row => string.Equals(row.Item.AbsolutePath, imagePath, StringComparison.OrdinalIgnoreCase));

        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(projectPath, vm.ProjectFilePath);
        Assert.Single(vm.ImageRows);
        Assert.Equal(imagePath, vm.SelectedRow!.Item.AbsolutePath);
        Assert.Single(vm.SelectedRow.Item.Annotations);

        vm.RedoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.ProjectFilePath);
        Assert.DoesNotContain(
            vm.ImageRows,
            row => string.Equals(row.Item.AbsolutePath, imagePath, StringComparison.OrdinalIgnoreCase));

        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        vm.AddClassCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(projectPath, vm.ProjectFilePath);
        Assert.Single(vm.SelectedRow!.Item.Annotations);
    }

    [AvaloniaFact]
    public async Task Undo_back_to_saved_post_import_step_preserves_project_file_path_and_clean_state()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        var dataset = WriteTinyDataset(scope.FileSystem);
        var oldPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "projects", $"old-{Guid.NewGuid():N}.annotator.json");
        var fooPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "projects", $"foo-{Guid.NewGuid():N}.annotator.json");
        var savePromptCount = 0;
        var dialogs = new StubFileDialogService
        {
            DataYamlPath = dataset,
            SaveProjectPath = () =>
            {
                savePromptCount++;
                return fooPath;
            },
        };

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(dialogs, new StubUserInteractionService());
        vm.ProjectFilePath = oldPath;
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.ProjectFilePath);

        await vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.Equal(1, savePromptCount);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);

        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.2, Height = 0.2 },
        });
        Assert.True(vm.IsDirty);

        vm.UndoCommand.Execute(null);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);
        Assert.False(vm.SaveProjectCommand.CanExecute(null));

        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.3, Y = 0.3, Width = 0.2, Height = 0.2 },
        });
        await vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.Equal(1, savePromptCount);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);

        vm.UndoCommand.Execute(null);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.True(vm.IsDirty);

        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(oldPath, vm.ProjectFilePath);

        vm.RedoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(fooPath, vm.ProjectFilePath);

        vm.RedoCommand.Execute(null);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);
    }

    [AvaloniaFact]
    public async Task Save_later_step_after_import_then_undo_past_import_and_redo_preserves_project_path()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        var dataset = WriteTinyDataset(scope.FileSystem);
        var oldPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "projects", $"old-{Guid.NewGuid():N}.annotator.json");
        var fooPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "projects", $"foo-{Guid.NewGuid():N}.annotator.json");
        var dialogs = new StubFileDialogService
        {
            DataYamlPath = dataset,
            SaveProjectPath = () => fooPath,
        };

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(dialogs, new StubUserInteractionService());
        vm.ProjectFilePath = oldPath;
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.ProjectFilePath);

        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        });
        await vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);

        vm.BeginAnnotationEdit();
        vm.SelectedRow!.Item.Annotations[0].Box!.X = 0.45;
        vm.CommitAnnotationEdit();
        Assert.True(vm.IsDirty);

        vm.UndoCommand.Execute(null);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);

        vm.UndoCommand.Execute(null);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.True(vm.IsDirty);

        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(oldPath, vm.ProjectFilePath);

        vm.RedoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.True(vm.IsDirty);

        vm.RedoCommand.Execute(null);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);
    }

    [AvaloniaFact]
    public async Task Import_from_unsaved_project_save_then_undo_across_import_restores_null_path()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        var dataset = WriteTinyDataset(scope.FileSystem);
        var fooPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "projects", $"foo-{Guid.NewGuid():N}.annotator.json");
        var dialogs = new StubFileDialogService
        {
            DataYamlPath = dataset,
            SaveProjectPath = () => fooPath,
        };

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(dialogs, new StubUserInteractionService());
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.ProjectFilePath);

        await vm.ImportYoloCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.ProjectFilePath);

        await vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);

        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.2, Height = 0.2 },
        });
        vm.UndoCommand.Execute(null);
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);

        vm.UndoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Null(vm.ProjectFilePath);

        vm.RedoCommand.Execute(null);
        await vm.WaitForImageLoadAsync();
        Assert.Equal(fooPath, vm.ProjectFilePath);
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public void ProjectHistory_subsequent_steps_after_import_do_not_leak_RestoresProjectFilePath()
    {
        var project = CreateMultiImageProject(1);
        var history = new ProjectHistory(project);
        history.SetCurrentProjectFilePath("/old.annotator.json");

        history.BeginBatch();
        project.Images[0].AbsolutePath = "/imported/img-0.png";
        Assert.True(history.EndBatch(project));
        history.TagImportReplacingProjectFile("/old.annotator.json");

        history.BeginBatch();
        project.Classes.Add(new LabelClass { Id = 1, Name = "dog", ColorArgb = "#FFFF8A65" });
        Assert.True(history.EndBatch(project));

        var before = ProjectStore.Clone(project);
        var after = ProjectStore.Clone(project);
        after.Images[0].Annotations[0].Box!.X = 0.5;
        history.CommitBeforeAndAfter(before, after);
        project = after;

        var beforeImage = history.CurrentSnapshot.Images[0];
        project.Images[0].Annotations[0].Box!.Y = 0.6;
        var afterImage = ImageSnapshot.From(project.Images[0]);
        history.CommitImageEdit(0, beforeImage, afterImage, project);

        for (var i = 0; i < 3; i++)
        {
            var undoneSameEpoch = history.TryUndo();
            Assert.NotNull(undoneSameEpoch);
            Assert.False(undoneSameEpoch!.Value.RestoresProjectFilePath);
            Assert.Null(undoneSameEpoch.Value.ProjectFilePath);
        }

        var undoneAcrossImport = history.TryUndo();
        Assert.NotNull(undoneAcrossImport);
        Assert.True(undoneAcrossImport!.Value.RestoresProjectFilePath);
        Assert.Equal("/old.annotator.json", undoneAcrossImport.Value.ProjectFilePath);

        var redoneAcrossImport = history.TryRedo();
        Assert.NotNull(redoneAcrossImport);
        Assert.True(redoneAcrossImport!.Value.RestoresProjectFilePath);
        Assert.Null(redoneAcrossImport.Value.ProjectFilePath);

        history.SetCurrentProjectFilePath("/saved.annotator.json");

        for (var i = 0; i < 3; i++)
        {
            var redoneSameEpoch = history.TryRedo();
            Assert.NotNull(redoneSameEpoch);
            Assert.False(redoneSameEpoch!.Value.RestoresProjectFilePath);
            Assert.Null(redoneSameEpoch.Value.ProjectFilePath);
        }

        for (var i = 0; i < 3; i++)
        {
            var undoneSameEpoch = history.TryUndo();
            Assert.NotNull(undoneSameEpoch);
            Assert.False(undoneSameEpoch!.Value.RestoresProjectFilePath);
            Assert.Null(undoneSameEpoch.Value.ProjectFilePath);
        }

        undoneAcrossImport = history.TryUndo();
        Assert.NotNull(undoneAcrossImport);
        Assert.True(undoneAcrossImport!.Value.RestoresProjectFilePath);
        Assert.Equal("/old.annotator.json", undoneAcrossImport.Value.ProjectFilePath);

        redoneAcrossImport = history.TryRedo();
        Assert.NotNull(redoneAcrossImport);
        Assert.True(redoneAcrossImport!.Value.RestoresProjectFilePath);
        Assert.Equal("/saved.annotator.json", redoneAcrossImport.Value.ProjectFilePath);
    }

    [AvaloniaFact]
    public async Task Blocked_image_switch_keeps_the_current_image()
    {
        using var scope = new TestFileSystemScope();
        var first = WriteFakePng(scope.FileSystem);
        var second = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { first, second });
        await vm.WaitForImageLoadAsync();
        Assert.Equal(first, vm.SelectedRow!.Item.AbsolutePath);

        vm.AllowImageSwitch = () => false;
        vm.SelectedRow = vm.ImageRows[1];
        Assert.Equal(first, vm.SelectedRow.Item.AbsolutePath);
        Assert.Contains("Enter", vm.StatusText, StringComparison.Ordinal);

        var sameImage = new ImageRowViewModel(vm.SelectedRow.Item);
        vm.SelectedRow = sameImage;
        Assert.Same(sameImage, vm.SelectedRow);

        vm.AllowImageSwitch = () => true;
        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();
        Assert.Equal(second, vm.SelectedRow.Item.AbsolutePath);
    }

    [AvaloniaFact]
    public async Task Blocked_undo_does_not_change_the_project()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();
        vm.AddClassCommand.Execute(null);
        Assert.Equal(2, vm.Classes.Count);

        vm.AllowImageSwitch = () => false;
        Assert.False(vm.CanSwitchImage);
        Assert.False(vm.UndoCommand.CanExecute(null));
        Assert.False(vm.LoadProjectCommand.CanExecute(null));
        Assert.False(vm.ImportYoloCommand.CanExecute(null));
        Assert.False(vm.OpenFilesCommand.CanExecute(null));
        Assert.False(vm.SaveProjectCommand.CanExecute(null));
        Assert.False(vm.ExportYoloCommand.CanExecute(null));
        Assert.False(vm.AddClassCommand.CanExecute(null));
        Assert.False(vm.EditClassesCommand.CanExecute(null));

        vm.UndoCommand.Execute(null);
        Assert.Equal(2, vm.Classes.Count);

        vm.AllowImageSwitch = () => true;
        Assert.True(vm.CanSwitchImage);
        Assert.True(vm.UndoCommand.CanExecute(null));
        Assert.True(vm.LoadProjectCommand.CanExecute(null));
        Assert.True(vm.ImportYoloCommand.CanExecute(null));
        Assert.True(vm.OpenFilesCommand.CanExecute(null));
        Assert.True(vm.SaveProjectCommand.CanExecute(null));
        Assert.True(vm.ExportYoloCommand.CanExecute(null));
        Assert.True(vm.AddClassCommand.CanExecute(null));
        Assert.True(vm.EditClassesCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Undo_creating_selected_class_falls_back_selected_class_to_remaining_class()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();
        Assert.Single(vm.Classes);
        var baseId = vm.Classes[0].Id;

        vm.AddClassCommand.Execute(null);
        Assert.Equal(2, vm.Classes.Count);
        Assert.Equal(vm.Classes[1].Id, vm.SelectedClassId);

        vm.UndoCommand.Execute(null);

        Assert.Single(vm.Classes);
        Assert.Equal(baseId, vm.SelectedClassId);
        Assert.Same(vm.Classes[0], vm.SelectedClassItem);

        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        });

        Assert.Equal(baseId, vm.SelectedRow!.Item.Annotations[0].ClassId);
        Assert.True(ProjectValidator.Validate(InMemoryFileSystem.Create(), vm.Project).IsValid);
    }

    [AvaloniaFact]
    public async Task Undo_and_redo_annotation_preserves_current_bitmap_without_redecoding()
    {
        using var scope = new TestFileSystemScope();
        var first = WriteFakePng(scope.FileSystem);
        var second = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { first, second });
        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();
        var bitmapBefore = vm.CurrentBitmap;
        Assert.NotNull(bitmapBefore);

        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
        });
        Assert.Same(bitmapBefore, vm.CurrentBitmap);

        vm.UndoCommand.Execute(null);
        Assert.Equal(second, vm.SelectedRow!.Item.AbsolutePath);
        Assert.Same(bitmapBefore, vm.CurrentBitmap);

        vm.RedoCommand.Execute(null);
        Assert.Equal(second, vm.SelectedRow!.Item.AbsolutePath);
        Assert.Same(bitmapBefore, vm.CurrentBitmap);
    }

    [Fact]
    public void CommitBeforeAndAfter_clones_before_snapshot_defensively()
    {
        var initial = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = "a.png",
                    Annotations =
                    [
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
                        },
                    ],
                },
            ],
        };
        var history = new ProjectHistory(initial);
        var before = ProjectStore.Clone(initial);
        var after = ProjectStore.Clone(initial);
        after.Images[0].Annotations[0].Box!.X = 0.5;

        history.CommitBeforeAndAfter(before, after);
        before.Images[0].Annotations[0].Box!.X = 0.75;

        var undone = history.TryUndo();
        Assert.NotNull(undone);
        Assert.Equal(0.1, undone!.Value.Project.Images[0].Annotations[0].Box!.X, 6);
    }

    [Fact]
    public void History_shares_unchanged_image_snapshots_across_single_image_edits()
    {
        var project = CreateMultiImageProject(3);
        var history = new ProjectHistory(project);

        history.BeginBatch();
        project.Images[1].Annotations[0].Box!.X = 0.65;
        Assert.True(history.EndBatch(project));

        var before = ProjectStore.Clone(project);
        var after = ProjectStore.Clone(project);
        after.Images[1].Annotations[0].Box!.Y = 0.75;
        history.CommitBeforeAndAfter(before, after);

        // Mutating live/caller instances afterward must not affect stored snapshots.
        project.Images[0].Annotations[0].Box!.X = 0.99;
        before.Images[2].Annotations[0].Box!.X = 0.88;

        Assert.Equal(3, history.StepCount);
        var step0 = history.GetStepSnapshot(0);
        var step1 = history.GetStepSnapshot(1);
        var step2 = history.GetStepSnapshot(2);

        Assert.Same(step0.Images[0], step1.Images[0]);
        Assert.Same(step0.Images[0], step2.Images[0]);
        Assert.Same(step0.Images[2], step1.Images[2]);
        Assert.Same(step0.Images[2], step2.Images[2]);
        Assert.NotSame(step0.Images[1], step1.Images[1]);
        Assert.NotSame(step1.Images[1], step2.Images[1]);

        var initial = history.TryUndo()!.Value.Project;
        Assert.Equal(0.1, initial.Images[0].Annotations[0].Box!.X, 6);
        Assert.Equal(0.1, initial.Images[1].Annotations[0].Box!.Y, 6);
        Assert.Equal(0.1, initial.Images[2].Annotations[0].Box!.X, 6);
    }

    [Fact]
    public void History_shares_remaining_image_snapshots_when_removing_first_image()
    {
        var project = CreateMultiImageProject(3);
        var history = new ProjectHistory(project);

        history.BeginBatch();
        project.Images.RemoveAt(0);
        Assert.True(history.EndBatch(project));

        var step0 = history.GetStepSnapshot(0);
        var step1 = history.GetStepSnapshot(1);
        Assert.Equal(2, step1.Images.Length);
        Assert.Same(step0.Images[1], step1.Images[0]);
        Assert.Same(step0.Images[2], step1.Images[1]);
    }

    [Fact]
    public void History_shares_image_snapshots_across_class_only_edits()
    {
        var project = CreateMultiImageProject(2);
        var history = new ProjectHistory(project);

        history.BeginBatch();
        project.Classes.Add(new LabelClass { Id = 1, Name = "dog", ColorArgb = "#FFFF8A65" });
        Assert.True(history.EndBatch(project));

        var step0 = history.GetStepSnapshot(0);
        var step1 = history.GetStepSnapshot(1);
        Assert.Same(step0.Images[0], step1.Images[0]);
        Assert.Same(step0.Images[1], step1.Images[1]);
    }

    [AvaloniaFact]
    public async Task Scoped_annotation_drag_shares_unchanged_images_and_preserves_image_rows_on_undo()
    {
        using var scope = new TestFileSystemScope();
        var first = WriteFakePng(scope.FileSystem);
        var second = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { first, second });
        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();

        var ann = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
        };
        vm.CommitAnnotation(ann);
        vm.SelectAnnotation(vm.CurrentAnnotations[0]);

        var row0Before = vm.ImageRows[0];
        var row1Before = vm.ImageRows[1];
        var bitmapBefore = vm.CurrentBitmap;
        var snapBeforeDrag = vm.History.CurrentSnapshot;

        vm.BeginAnnotationEdit();
        vm.SelectedRow.Item.Annotations[0].Box!.X = 0.55;
        vm.CommitAnnotationEdit();

        var snapAfterDrag = vm.History.CurrentSnapshot;
        Assert.Same(snapBeforeDrag.Images[0], snapAfterDrag.Images[0]);
        Assert.NotSame(snapBeforeDrag.Images[1], snapAfterDrag.Images[1]);

        vm.UndoCommand.Execute(null);
        Assert.Same(row0Before, vm.ImageRows[0]);
        Assert.Same(row1Before, vm.ImageRows[1]);
        Assert.Same(bitmapBefore, vm.CurrentBitmap);
        Assert.InRange(vm.SelectedRow.Item.Annotations[0].Box!.X, 0.09, 0.11);
        Assert.NotNull(vm.SelectedAnnotation);
        Assert.Equal(ann.Id, vm.SelectedAnnotation!.Id);

        vm.RedoCommand.Execute(null);
        Assert.Same(row0Before, vm.ImageRows[0]);
        Assert.Same(row1Before, vm.ImageRows[1]);
        Assert.InRange(vm.SelectedRow.Item.Annotations[0].Box!.X, 0.54, 0.56);
    }

    [AvaloniaFact]
    public async Task CancelAnnotationEdit_and_noop_CommitAnnotationEdit_do_not_record_history()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages(new[] { imagePath });
        await vm.WaitForImageLoadAsync();
        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 },
        });
        vm.MarkProjectClean();
        var stepsBefore = vm.History.StepCount;

        vm.BeginAnnotationEdit();
        vm.CancelAnnotationEdit();
        vm.CommitAnnotationEdit();
        Assert.Equal(stepsBefore, vm.History.StepCount);
        Assert.False(vm.IsDirty);

        vm.BeginAnnotationEdit();
        vm.CommitAnnotationEdit();
        Assert.Equal(stepsBefore, vm.History.StepCount);
        Assert.False(vm.IsDirty);
    }

    [AvaloniaFact]
    public async Task Pending_annotation_edit_is_cleared_by_undo_load_and_image_switch()
    {
        using var scope = new TestFileSystemScope();
        var first = WriteFakePng(scope.FileSystem);
        var second = WriteFakePng(scope.FileSystem);
        var savedPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "projects", $"saved-{Guid.NewGuid():N}.annotator.json");
        var savedProject = CreateMultiImageProject(1);
        savedProject.Images[0].AbsolutePath = first;
        ProjectStore.Save(scope.FileSystem, savedProject, savedPath);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService { LoadProjectPath = savedPath },
            new StubUserInteractionService());
        vm.AddImages(new[] { first, second });
        await vm.WaitForImageLoadAsync();

        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        });
        vm.CommitAnnotation(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.4, Y = 0.4, Width = 0.2, Height = 0.2 },
        });

        // 1. Undo mid-edit clears pendingImageEdit so a stale CommitAnnotationEdit does not wipe Redo.
        vm.BeginAnnotationEdit();
        vm.SelectedRow!.Item.Annotations[0].Box!.X = 0.7;
        vm.UndoCommand.Execute(null);
        Assert.Single(vm.SelectedRow.Item.Annotations);
        Assert.True(vm.RedoCommand.CanExecute(null));
        var stepsAfterUndo = vm.History.StepCount;

        vm.CommitAnnotationEdit();
        Assert.Single(vm.SelectedRow.Item.Annotations);
        Assert.True(vm.RedoCommand.CanExecute(null));
        Assert.Equal(stepsAfterUndo, vm.History.StepCount);

        // 2. Switching SelectedRow mid-edit clears pendingImageEdit without committing or wiping Redo.
        vm.BeginAnnotationEdit();
        vm.SelectedRow.Item.Annotations[0].Box!.X = 0.6;
        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();
        var stepsAfterSwitch = vm.History.StepCount;

        vm.CommitAnnotationEdit();
        Assert.Equal(stepsAfterSwitch, vm.History.StepCount);
        Assert.True(vm.RedoCommand.CanExecute(null));
        Assert.InRange(vm.History.CurrentSnapshot.Images[0].ToMutable().Annotations[0].Box!.X, 0.09, 0.11);

        // 3. Loading a project mid-edit clears pendingImageEdit and keeps the loaded project clean.
        vm.SelectedRow = vm.ImageRows[0];
        await vm.WaitForImageLoadAsync();
        vm.BeginAnnotationEdit();
        vm.SelectedRow.Item.Annotations[0].Box!.X = 0.55;
        vm.MarkProjectClean();
        await vm.LoadProjectCommand.ExecuteAsync(null);
        await vm.WaitForImageLoadAsync();
        Assert.False(vm.IsDirty);

        vm.CommitAnnotationEdit();
        Assert.False(vm.IsDirty);
        Assert.InRange(vm.SelectedRow!.Item.Annotations[0].Box!.X, 0.09, 0.11);
    }

    [Fact]
    public void Large_project_single_image_edit_and_undo_shares_snapshots()
    {
        const int imageCount = 2000;
        var project = CreateMultiImageProject(imageCount, annotationsPerImage: 10);
        var history = new ProjectHistory(project);

        var targetIndex = 1234;
        var currentSnap = history.CurrentSnapshot;
        var beforeImage = currentSnap.Images[targetIndex];
        project.Images[targetIndex].Annotations[0].Box!.X = 0.77;
        var afterImage = ImageSnapshot.From(project.Images[targetIndex]);

        history.CommitImageEdit(targetIndex, beforeImage, afterImage, project);

        Assert.Equal(2, history.StepCount);
        var step0 = history.GetStepSnapshot(0);
        var step1 = history.GetStepSnapshot(1);
        Assert.Same(step0.Images[0], step1.Images[0]);
        Assert.Same(step0.Images[imageCount - 1], step1.Images[imageCount - 1]);
        Assert.NotSame(step0.Images[targetIndex], step1.Images[targetIndex]);

        var undone = history.TryUndo();
        Assert.NotNull(undone);
        Assert.Equal(0.1, undone!.Value.Project.Images[targetIndex].Annotations[0].Box!.X, 6);
    }

    private static AnnotationProject CreateMultiImageProject(int imageCount, int annotationsPerImage = 1)
    {
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
        };
        for (var i = 0; i < imageCount; i++)
        {
            var item = new ImageItem { AbsolutePath = $"/tmp/img-{i}.png" };
            for (var a = 0; a < annotationsPerImage; a++)
            {
                item.Annotations.Add(new Annotation
                {
                    ClassId = 0,
                    Kind = AnnotationKind.Box,
                    Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
                });
            }

            project.Images.Add(item);
        }

        return project;
    }

    private static string WriteFakePng(MockFileSystem fs)
    {
        var path = InMemoryFileSystem.PreparePath(fs, "images", $"annotator-undo-{Guid.NewGuid():N}.png");
        fs.File.WriteAllBytes(path, TinyPng);
        return path;
    }

    private static string WriteTinyDataset(MockFileSystem fs)
    {
        var root = $"annotator-yolo-{Guid.NewGuid():N}";
        var frame = InMemoryFileSystem.PreparePath(fs, root, "images", "train", "frame.png");
        fs.File.WriteAllBytes(frame, TinyPng);
        var yaml = InMemoryFileSystem.PreparePath(fs, root, "data.yaml");
        fs.File.WriteAllText(
            yaml,
            "path: .\ntrain: images/train\nnames:\n  - cat\n");
        return yaml;
    }
}
