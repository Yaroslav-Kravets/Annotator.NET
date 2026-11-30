// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Models;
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
        var vm = new MainViewModel();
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
        Assert.True(vm.ClassesDirty);

        vm.UndoCommand.Execute(null);

        Assert.Equal(originalName, vm.Classes[0].Name);
        Assert.Equal(originalColor, vm.Classes[0].ColorArgb);
    }

    [AvaloniaFact]
    public void Apply_same_classes_does_not_mark_dirty()
    {
        var vm = new MainViewModel();
        vm.AddClassCommand.Execute(null);
        vm.MarkProjectClean();
        vm.MarkClassesClean();
        var current = vm.Classes[0];

        vm.ApplyEditedClasses(new[]
        {
            new LabelClass { Id = current.Id, Name = current.Name, ColorArgb = current.ColorArgb },
        });

        Assert.False(vm.IsDirty);
        Assert.False(vm.ClassesDirty);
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
