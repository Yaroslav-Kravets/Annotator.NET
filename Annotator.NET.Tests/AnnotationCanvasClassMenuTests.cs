// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.Collections.ObjectModel;
using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Models;
using Annotator.NET.ViewModels;
using Annotator.NET.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

public class AnnotationCanvasClassMenuTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public void Class_context_menu_enables_toggle_indicator_for_current_class_only()
    {
        using var bitmap = DecodeTinyBitmap();
        var ann = new Annotation
        {
            ClassId = 0,
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.5, Height = 0.5 },
        };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Select,
            Annotations = new ObservableCollection<Annotation> { ann },
            LabelClasses = new ObservableCollection<LabelClass>
            {
                new() { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" },
                new() { Id = 1, Name = "dog", ColorArgb = "#FF81C784" },
            },
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(90, 90), MouseButton.Right);
        window.MouseUp(new Point(90, 90), MouseButton.Right);
        Dispatcher.UIThread.RunJobs();

        var menu = canvas.ActiveClassMenu;
        Assert.NotNull(menu);
        Assert.True(menu!.IsOpen);

        var items = menu.Items.OfType<MenuItem>().ToList();
        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.Equal(MenuItemToggleType.CheckBox, item.ToggleType));
        Assert.True(items[0].IsChecked);
        Assert.False(items[1].IsChecked);

        var checkedPresenter = items[0].GetVisualDescendants().OfType<ContentControl>()
            .Single(c => c.Name == "PART_ToggleIconPresenter");
        var uncheckedPresenter = items[1].GetVisualDescendants().OfType<ContentControl>()
            .Single(c => c.Name == "PART_ToggleIconPresenter");
        Assert.True(checkedPresenter.IsVisible);
        Assert.NotNull(checkedPresenter.Content);
        Assert.False(uncheckedPresenter.IsVisible);

        menu.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.ActiveClassMenu);

        window.Close();
    }

    [AvaloniaFact]
    public async Task Clicking_current_class_in_context_menu_syncs_selected_class_without_undo_or_dirtying()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "sample.png");
        scope.FileSystem.File.WriteAllBytes(imagePath, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService { ConfirmResult = true });
        vm.AddImages([imagePath]);
        await vm.WaitForImageLoadAsync();
        vm.AddClassCommand.Execute(null);
        Assert.Equal(2, vm.Classes.Count);

        vm.SelectedClassId = 0;
        var ann = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.5, Height = 0.5 },
        };
        vm.CommitAnnotation(ann);
        vm.MarkProjectClean();
        vm.SelectedClassId = 1;
        vm.CurrentTool = EditorTool.Select;
        Dispatcher.UIThread.RunJobs();

        var canvas = window.FindControl<AnnotationCanvas>("Canvas");
        Assert.NotNull(canvas);

        RightClickBoxCenter(window, canvas!);
        var menu = canvas!.ActiveClassMenu;
        Assert.NotNull(menu);

        var items = menu!.Items.OfType<MenuItem>().ToList();
        Assert.Equal(2, items.Count);
        Assert.True(items[0].IsChecked);
        Assert.False(items[1].IsChecked);

        items[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, ann.ClassId);
        Assert.Equal(0, vm.SelectedClassId);
        Assert.Same(vm.Classes[0], vm.SelectedClassItem);
        Assert.Same(ann, vm.SelectedAnnotation);
        Assert.False(vm.IsDirty);
        Assert.False(vm.SaveProjectCommand.CanExecute(null));

        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(vm.CurrentAnnotations);

        vm.MarkProjectClean();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Clicking_different_class_in_context_menu_changes_class_syncs_selection_and_is_undoable()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "sample.png");
        scope.FileSystem.File.WriteAllBytes(imagePath, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService { ConfirmResult = true });
        vm.AddImages([imagePath]);
        await vm.WaitForImageLoadAsync();
        vm.AddClassCommand.Execute(null);

        vm.SelectedClassId = 0;
        var ann = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.5, Height = 0.5 },
        };
        vm.CommitAnnotation(ann);
        vm.MarkProjectClean();
        vm.CurrentTool = EditorTool.Select;
        Dispatcher.UIThread.RunJobs();

        var canvas = window.FindControl<AnnotationCanvas>("Canvas");
        Assert.NotNull(canvas);

        RightClickBoxCenter(window, canvas!);
        var menu = canvas!.ActiveClassMenu;
        Assert.NotNull(menu);

        var items = menu!.Items.OfType<MenuItem>().ToList();
        items[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, ann.ClassId);
        Assert.Equal(1, vm.SelectedClassId);
        Assert.Same(vm.Classes[1], vm.SelectedClassItem);
        Assert.Same(ann, vm.SelectedAnnotation);
        Assert.True(vm.IsDirty);
        Assert.True(vm.SaveProjectCommand.CanExecute(null));

        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(vm.CurrentAnnotations);
        Assert.Equal(0, vm.CurrentAnnotations[0].ClassId);

        vm.MarkProjectClean();
        window.Close();
    }

    private static void RightClickBoxCenter(Window window, AnnotationCanvas canvas)
    {
        var side = Math.Min(canvas.Bounds.Width, canvas.Bounds.Height);
        var imgX = (canvas.Bounds.Width - side) / 2;
        var imgY = (canvas.Bounds.Height - side) / 2;
        var clickInCanvas = new Point(imgX + (0.45 * side), imgY + (0.45 * side));
        var clickInWindow = canvas.TranslatePoint(clickInCanvas, window);
        Assert.True(clickInWindow.HasValue);
        window.MouseDown(clickInWindow!.Value, MouseButton.Right);
        window.MouseUp(clickInWindow.Value, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
    }

    private static Bitmap DecodeTinyBitmap()
    {
        using var ms = new MemoryStream(TinyPng);
        return new Bitmap(ms);
    }
}
