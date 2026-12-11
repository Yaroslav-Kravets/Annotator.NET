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
using Avalonia.Media;
using Xunit;

public class ClassEditorTests
{
    [Fact]
    public async Task Remove_last_class_is_disabled()
    {
        var editor = Create(new LabelClass { Id = 0, Name = "a", ColorArgb = "#FF112233" });

        Assert.False(editor.RemoveRowCommand.CanExecute(editor.Rows[0]));
        await editor.RemoveRowCommand.ExecuteAsync(editor.Rows[0]);

        Assert.Single(editor.Rows);
    }

    [Fact]
    public async Task Remove_in_use_class_is_blocked()
    {
        var editor = Create(
            new HashSet<int> { 0 },
            new LabelClass { Id = 0, Name = "a", ColorArgb = "#FF112233" },
            new LabelClass { Id = 1, Name = "b", ColorArgb = "#FF445566" });

        await editor.RemoveRowCommand.ExecuteAsync(editor.Rows[0]);

        Assert.Equal(2, editor.Rows.Count);
    }

    [Fact]
    public async Task Remove_cancelled_keeps_the_row()
    {
        var editor = Create(
            confirm: false,
            new LabelClass { Id = 0, Name = "a", ColorArgb = "#FF112233" },
            new LabelClass { Id = 1, Name = "b", ColorArgb = "#FF445566" });

        await editor.RemoveRowCommand.ExecuteAsync(editor.Rows[1]);

        Assert.Equal(2, editor.Rows.Count);
    }

    [Fact]
    public async Task Remove_confirmed_drops_the_row()
    {
        var editor = Create(
            confirm: true,
            new LabelClass { Id = 0, Name = "a", ColorArgb = "#FF112233" },
            new LabelClass { Id = 1, Name = "b", ColorArgb = "#FF445566" });

        await editor.RemoveRowCommand.ExecuteAsync(editor.Rows[1]);

        Assert.Single(editor.Rows);
        Assert.Equal(0, editor.Rows[0].Id);
    }

    [Fact]
    public void Empty_name_is_rejected()
    {
        var editor = Create(new LabelClass { Id = 0, Name = "a", ColorArgb = "#FF112233" });
        editor.Rows[0].Name = "  ";

        Assert.False(editor.TryBuild(out _, out var validation));
        Assert.Contains(validation.Errors, e => e.Contains("empty", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Add_row_assigns_next_id_and_default_color()
    {
        var editor = Create(new LabelClass { Id = 0, Name = "a", ColorArgb = "#FF112233" });

        editor.AddRowCommand.Execute(null);

        Assert.Equal(1, editor.Rows[1].Id);
        Assert.Equal("class1", editor.Rows[1].Name);
        Assert.Equal("#FFFFB74D", editor.Rows[1].ToLabelClass().ColorArgb);
    }

    [Fact]
    public void Unchanged_color_keeps_the_original_hex()
    {
        var editor = Create(new LabelClass { Id = 0, Name = "a", ColorArgb = "#ff112233" });

        Assert.True(editor.TryBuild(out var classes, out var validation));
        Assert.True(validation.IsValid);
        Assert.Equal("#ff112233", classes[0].ColorArgb);
        Assert.Equal("a", classes[0].Name);
    }

    [Fact]
    public void Changed_color_is_written_as_argb_hex()
    {
        var editor = Create(new LabelClass { Id = 0, Name = "a", ColorArgb = "#FF112233" });
        editor.Rows[0].Color = Color.Parse("#FF00FF00");

        Assert.True(editor.TryBuild(out var classes, out _));
        Assert.Equal("#FF00FF00", classes[0].ColorArgb);
    }

    [AvaloniaFact]
    public void Apply_edited_classes_updates_name_and_color_and_undo_restores()
    {
        using var vm = new MainViewModel(InMemoryFileSystem.Create());
        vm.AddClassCommand.Execute(null);
        var id = vm.Classes[0].Id;
        var originalName = vm.Classes[0].Name;
        var originalColor = vm.Classes[0].ColorArgb;

        vm.ApplyEditedClasses(new[]
        {
            new LabelClass { Id = id, Name = "bee", ColorArgb = "#FF010203" },
        });

        Assert.Equal("bee", vm.Classes[0].Name);
        Assert.Equal("#FF010203", vm.Classes[0].ColorArgb);
        Assert.Equal(id, vm.SelectedClassId);

        vm.UndoCommand.Execute(null);

        Assert.Equal(originalName, vm.Classes[0].Name);
        Assert.Equal(originalColor, vm.Classes[0].ColorArgb);
    }

    [AvaloniaFact]
    public void Apply_same_classes_does_not_mark_dirty()
    {
        using var vm = new MainViewModel(InMemoryFileSystem.Create());
        vm.AddClassCommand.Execute(null);
        vm.MarkProjectClean();
        var current = vm.Classes[0];

        vm.ApplyEditedClasses(new[]
        {
            new LabelClass { Id = current.Id, Name = current.Name, ColorArgb = current.ColorArgb },
        });

        Assert.False(vm.IsDirty);
    }

    [AvaloniaFact]
    public async Task Import_classes_merge_replaces_entries_sorts_by_id_and_notifies_collection_changed()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "merge.annotator-classes.json");
        ClassStore.Save(
            scope.FileSystem,
            [
                new LabelClass { Id = 2, Name = "wasp", ColorArgb = "#FFABCDEF" },
                new LabelClass { Id = 0, Name = "bee", ColorArgb = "#FF010203" },
            ],
            path);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService { LoadClassesPath = path },
            new StubUserInteractionService { ClassImportResult = ClassImportChoice.Merge });
        vm.AddClassCommand.Execute(null);
        var originalInstance = vm.Classes[0];
        var collectionChangedCount = 0;
        vm.Classes.CollectionChanged += (_, _) => collectionChangedCount++;

        await vm.LoadClassesCommand.ExecuteAsync(null);

        Assert.True(collectionChangedCount > 0);
        Assert.Equal(2, vm.Classes.Count);
        Assert.Equal(0, vm.Classes[0].Id);
        Assert.Equal("bee", vm.Classes[0].Name);
        Assert.Equal("#FF010203", vm.Classes[0].ColorArgb);
        Assert.NotSame(originalInstance, vm.Classes[0]);
        Assert.Equal(2, vm.Classes[1].Id);
        Assert.Equal("wasp", vm.Classes[1].Name);
        Assert.Equal(0, vm.SelectedClassId);
        Assert.Same(vm.Classes[0], vm.SelectedClassItem);
        Assert.True(vm.IsDirty);
    }

    [AvaloniaFact]
    public async Task Import_classes_replace_replaces_all_classes_and_syncs_selected_class()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "replace.annotator-classes.json");
        ClassStore.Save(
            scope.FileSystem,
            [
                new LabelClass { Id = 5, Name = "flower", ColorArgb = "#FF112233" },
            ],
            path);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(
            new StubFileDialogService { LoadClassesPath = path },
            new StubUserInteractionService { ClassImportResult = ClassImportChoice.Replace });
        vm.AddClassCommand.Execute(null);

        await vm.LoadClassesCommand.ExecuteAsync(null);

        Assert.Single(vm.Classes);
        Assert.Equal(5, vm.Classes[0].Id);
        Assert.Equal("flower", vm.Classes[0].Name);
        Assert.Equal(5, vm.SelectedClassId);
        Assert.Same(vm.Classes[0], vm.SelectedClassItem);
    }

    [AvaloniaFact]
    public async Task Import_classes_cancel_preserves_existing_classes_path_and_history()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "cancel.annotator-classes.json");
        ClassStore.Save(
            scope.FileSystem,
            [
                new LabelClass { Id = 0, Name = "overwritten", ColorArgb = "#FF010203" },
                new LabelClass { Id = 2, Name = "added", ColorArgb = "#FFABCDEF" },
            ],
            path);

        var ui = new StubUserInteractionService { ClassImportResult = ClassImportChoice.Cancel };
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService { LoadClassesPath = path }, ui);
        vm.AddClassCommand.Execute(null);
        var originalClass = vm.Classes[0];
        var previousStatus = vm.StatusText;

        await vm.LoadClassesCommand.ExecuteAsync(null);

        Assert.Equal(1, ui.ConfirmClassImportCallCount);
        Assert.Single(vm.Classes);
        Assert.Same(originalClass, vm.Classes[0]);
        Assert.Equal("class0", vm.Classes[0].Name);
        Assert.Null(vm.ClassesFilePath);
        Assert.Equal(previousStatus, vm.StatusText);
    }

    private static ClassEditorViewModel Create(params LabelClass[] classes)
        => Create(used: null, confirm: true, classes);

    private static ClassEditorViewModel Create(IReadOnlySet<int> used, params LabelClass[] classes)
        => Create(used, confirm: true, classes);

    private static ClassEditorViewModel Create(bool confirm, params LabelClass[] classes)
        => Create(used: null, confirm, classes);

    private static ClassEditorViewModel Create(IReadOnlySet<int>? used, bool confirm, params LabelClass[] classes)
        => new(classes, used ?? new HashSet<int>(), new StubUserInteractionService { ConfirmResult = confirm });
}
