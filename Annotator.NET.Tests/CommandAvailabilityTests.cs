// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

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
        var vm = new MainViewModel();

        Assert.False(vm.SaveProjectCommand.CanExecute(null));
        Assert.False(vm.ExportYoloCommand.CanExecute(null));
        Assert.False(vm.DeleteSelectedAnnotationCommand.CanExecute(null));
        Assert.False(vm.SaveClassesCommand.CanExecute(null));
        Assert.False(vm.HasCurrentImage);
    }

    [Fact]
    public void Adding_class_marks_dirty_and_enables_save()
    {
        var vm = new MainViewModel();
        vm.AddClassCommand.Execute(null);

        Assert.True(vm.IsDirty);
        Assert.True(vm.ClassesDirty);
        Assert.True(vm.SaveProjectCommand.CanExecute(null));
        Assert.True(vm.SaveClassesCommand.CanExecute(null));
        Assert.False(vm.DeleteSelectedClassCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Images_enable_export_and_selection_gates_delete()
    {
        var path = WriteTempPng();
        var vm = new MainViewModel();
        vm.AddImages(new[] { path });

        Assert.True(vm.ExportYoloCommand.CanExecute(null));
        Assert.True(vm.HasCurrentImage);
        Assert.False(vm.DeleteSelectedAnnotationCommand.CanExecute(null));

        var ann = new Annotation { Kind = AnnotationKind.Box, Box = new NormalizedBox { X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 } };
        vm.SelectedRow!.Item.Annotations.Add(ann);
        vm.SelectAnnotation(ann);
        Assert.True(vm.DeleteSelectedAnnotationCommand.CanExecute(null));

        vm.SelectedRow = null;
        Assert.False(vm.DeleteSelectedAnnotationCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Save_to_known_path_clears_dirty_but_keeps_export_enabled()
    {
        var path = WriteTempPng();
        var projectPath = Path.Combine(Path.GetTempPath(), $"cmd-avail-{Guid.NewGuid():N}.annotator.json");
        var vm = new MainViewModel();
        var dialogs = new StubFileDialogService();
        vm.AttachServices(dialogs, new StubUserInteractionService());
        vm.AddImages(new[] { path });
        vm.ProjectFilePath = projectPath;

        await vm.SaveProjectCommand.ExecuteAsync(null);

        Assert.False(vm.IsDirty);
        Assert.True(vm.ExportYoloCommand.CanExecute(null));
        try
        {
            File.Delete(projectPath);
        }
        catch
        {
            // best effort
        }
    }

    [Fact]
    public void Apply_name_disabled_until_name_changes()
    {
        var vm = new MainViewModel();
        vm.AddClassCommand.Execute(null);

        Assert.False(vm.ApplyClassRenameCommand.CanExecute(null));
        vm.EditClassName = "renamed";
        Assert.True(vm.ApplyClassRenameCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Previous_next_disabled_with_single_image()
    {
        var path = WriteTempPng();
        var vm = new MainViewModel();
        vm.AddImages(new[] { path });

        Assert.False(vm.PreviousImageCommand.CanExecute(null));
        Assert.False(vm.NextImageCommand.CanExecute(null));
    }

    private static string WriteTempPng()
    {
        var path = Path.Combine(Path.GetTempPath(), $"annotator-test-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, TinyPng);
        return path;
    }
}
