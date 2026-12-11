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

    [AvaloniaFact]
    public void Polygon_closed_by_clicking_first_vertex_defers_class_menu_until_release_and_allows_next_polygon()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas, created) = ShowPolygonCanvas(bitmap);

        PlacePolygonVertices(window, new Point(50, 50), new Point(150, 50), new Point(100, 150));
        Assert.True(canvas.HasOpenPolygon);
        Assert.Empty(created);

        window.MouseDown(new Point(50, 50), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Single(created);
        Assert.False(canvas.HasOpenPolygon);
        Assert.Null(canvas.ActiveClassMenu);
        Assert.True(canvas.IsDragPointerCaptured);

        window.MouseUp(new Point(50, 50), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.IsDragPointerCaptured);
        var menu = canvas.ActiveClassMenu;
        Assert.NotNull(menu);
        Assert.True(menu!.IsOpen);

        menu.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.ActiveClassMenu);

        window.MouseDown(new Point(70, 70), MouseButton.Left);
        window.MouseUp(new Point(70, 70), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasOpenPolygon);

        window.Close();
    }

    [AvaloniaFact]
    public void Polygon_closed_by_double_click_defers_class_menu_until_release_and_allows_next_polygon()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas, created) = ShowPolygonCanvas(bitmap);

        PlacePolygonVertices(window, new Point(50, 50), new Point(150, 50));
        window.MouseDown(new Point(100, 150), MouseButton.Left);
        window.MouseUp(new Point(100, 150), MouseButton.Left);
        window.MouseDown(new Point(100, 150), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Single(created);
        Assert.False(canvas.HasOpenPolygon);
        Assert.Null(canvas.ActiveClassMenu);
        Assert.True(canvas.IsDragPointerCaptured);

        window.MouseUp(new Point(100, 150), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.IsDragPointerCaptured);
        var menu = canvas.ActiveClassMenu;
        Assert.NotNull(menu);
        Assert.True(menu!.IsOpen);

        menu.Close();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(70, 70), MouseButton.Left);
        window.MouseUp(new Point(70, 70), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasOpenPolygon);

        window.Close();
    }

    [AvaloniaFact]
    public void Polygon_closed_by_enter_opens_class_menu_immediately()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas, created) = ShowPolygonCanvas(bitmap);

        PlacePolygonVertices(window, new Point(50, 50), new Point(150, 50), new Point(100, 150));

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Single(created);
        Assert.False(canvas.HasOpenPolygon);
        Assert.NotNull(canvas.ActiveClassMenu);
        Assert.True(canvas.ActiveClassMenu!.IsOpen);

        canvas.ActiveClassMenu.Close();
        Dispatcher.UIThread.RunJobs();
        window.Close();
    }

    [AvaloniaFact]
    public void Polygon_closed_by_pointer_released_outside_canvas_opens_menu_and_clears_suppression()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas, created) = ShowPolygonCanvas(bitmap);

        PlacePolygonVertices(window, new Point(50, 50), new Point(150, 50), new Point(100, 150));

        window.MouseDown(new Point(50, 50), MouseButton.Left);
        window.MouseMove(new Point(-20, -20));
        Dispatcher.UIThread.RunJobs();

        Assert.Single(created);
        Assert.Null(canvas.ActiveClassMenu);
        Assert.True(canvas.IsDragPointerCaptured);

        window.MouseUp(new Point(-20, -20), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.IsDragPointerCaptured);
        var menu = canvas.ActiveClassMenu;
        Assert.NotNull(menu);
        Assert.True(menu!.IsOpen);

        menu.Close();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(70, 70), MouseButton.Left);
        window.MouseUp(new Point(70, 70), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasOpenPolygon);

        window.Close();
    }

    [AvaloniaFact]
    public void Polygon_pointer_close_interrupted_before_release_resets_suppression_and_cancels_deferred_menu()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas, created) = ShowPolygonCanvas(bitmap);

        // 1. Interrupted by CancelActiveDrag() before release.
        PlacePolygonVertices(window, new Point(50, 50), new Point(150, 50), new Point(100, 150));
        window.MouseDown(new Point(50, 50), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(created);
        Assert.True(canvas.IsDragPointerCaptured);

        canvas.CancelActiveDrag();
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.IsDragPointerCaptured);
        Assert.Null(canvas.ActiveClassMenu);

        window.MouseDown(new Point(70, 70), MouseButton.Left);
        window.MouseUp(new Point(70, 70), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.HasOpenPolygon);
        Assert.Null(canvas.ActiveClassMenu);

        // 2. Interrupted by ToolProperty.Changed before release.
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        PlacePolygonVertices(window, new Point(50, 50), new Point(150, 50), new Point(100, 150));
        window.MouseDown(new Point(50, 50), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, created.Count);
        Assert.True(canvas.IsDragPointerCaptured);

        canvas.Tool = EditorTool.Select;
        canvas.Tool = EditorTool.Polygon;
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.IsDragPointerCaptured);
        Assert.Null(canvas.ActiveClassMenu);

        window.MouseDown(new Point(70, 70), MouseButton.Left);
        window.MouseUp(new Point(70, 70), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.HasOpenPolygon);
        Assert.Null(canvas.ActiveClassMenu);

        // 3. Interrupted by OnPointerCaptureLost before release.
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        PlacePolygonVertices(window, new Point(50, 50), new Point(150, 50), new Point(100, 150));
        window.MouseDown(new Point(50, 50), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, created.Count);
        Assert.True(canvas.IsDragPointerCaptured);

        canvas.RaiseEvent(new PointerCaptureLostEventArgs(
            canvas,
            new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true)));
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.IsDragPointerCaptured);
        Assert.Null(canvas.ActiveClassMenu);

        window.MouseDown(new Point(70, 70), MouseButton.Left);
        window.MouseUp(new Point(70, 70), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.HasOpenPolygon);
        Assert.Null(canvas.ActiveClassMenu);

        window.Close();
    }

    [AvaloniaFact]
    public void Class_context_menu_closes_when_image_tool_annotations_or_classes_change()
    {
        using var bitmap1 = DecodeTinyBitmap();
        using var bitmap2 = DecodeTinyBitmap();
        var ann = new Annotation
        {
            ClassId = 0,
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.5, Height = 0.5 },
        };
        var annotations = new ObservableCollection<Annotation> { ann };
        var classes = new ObservableCollection<LabelClass>
        {
            new() { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" },
            new() { Id = 1, Name = "dog", ColorArgb = "#FF81C784" },
        };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap1,
            Tool = EditorTool.Select,
            Annotations = annotations,
            LabelClasses = classes,
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        ContextMenu OpenMenu()
        {
            window.MouseDown(new Point(90, 90), MouseButton.Right);
            window.MouseUp(new Point(90, 90), MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            var active = canvas.ActiveClassMenu;
            Assert.NotNull(active);
            Assert.True(active!.IsOpen);
            return active;
        }

        // 1. Image change closes menu.
        var menu = OpenMenu();
        canvas.Image = bitmap2;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.ActiveClassMenu);
        Assert.False(menu.IsOpen);

        // 2. Tool change closes menu.
        menu = OpenMenu();
        canvas.Tool = EditorTool.Box;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.ActiveClassMenu);
        Assert.False(menu.IsOpen);

        // 3. ObservableCollection mutation of Annotations closes menu.
        canvas.Tool = EditorTool.Select;
        menu = OpenMenu();
        annotations.Add(new Annotation
        {
            ClassId = 1,
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.75, Y = 0.75, Width = 0.2, Height = 0.2 },
        });
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.ActiveClassMenu);
        Assert.False(menu.IsOpen);

        // 4. Annotations property replacement closes menu.
        menu = OpenMenu();
        canvas.Annotations = new ObservableCollection<Annotation> { ann };
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.ActiveClassMenu);
        Assert.False(menu.IsOpen);

        // 5. ObservableCollection mutation of LabelClasses closes menu.
        menu = OpenMenu();
        classes.Add(new LabelClass { Id = 2, Name = "bird", ColorArgb = "#FFFFB74D" });
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.ActiveClassMenu);
        Assert.False(menu.IsOpen);

        // 6. LabelClasses property replacement closes menu.
        menu = OpenMenu();
        canvas.LabelClasses = new ObservableCollection<LabelClass>(classes);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.ActiveClassMenu);
        Assert.False(menu.IsOpen);

        window.Close();
    }

    [AvaloniaFact]
    public async Task Class_context_menu_closes_across_image_switch_and_undo_in_main_window()
    {
        using var scope = new TestFileSystemScope();
        var first = InMemoryFileSystem.PreparePath(scope.FileSystem, "first.png");
        var second = InMemoryFileSystem.PreparePath(scope.FileSystem, "second.png");
        scope.FileSystem.File.WriteAllBytes(first, TinyPng);
        scope.FileSystem.File.WriteAllBytes(second, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService { ConfirmResult = true });
        vm.AddImages([first, second]);
        await vm.WaitForImageLoadAsync();
        vm.AddClassCommand.Execute(null);

        var ann = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.5, Height = 0.5 },
        };
        vm.CommitAnnotation(ann);
        vm.CurrentTool = EditorTool.Select;
        Dispatcher.UIThread.RunJobs();

        var canvas = window.FindControl<AnnotationCanvas>("Canvas");
        Assert.NotNull(canvas);

        RightClickBoxCenter(window, canvas!);
        var menuAfterRightClick = canvas!.ActiveClassMenu;
        Assert.NotNull(menuAfterRightClick);
        Assert.True(menuAfterRightClick!.IsOpen);
        Assert.True(vm.NextImageCommand.CanExecute(null));

        vm.NextImageCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        await vm.WaitForImageLoadAsync();
        Assert.Equal(second, vm.SelectedRow!.Item.AbsolutePath);
        Assert.Null(canvas.ActiveClassMenu);
        Assert.False(menuAfterRightClick.IsOpen);

        vm.PreviousImageCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        await vm.WaitForImageLoadAsync();
        Assert.Equal(first, vm.SelectedRow.Item.AbsolutePath);

        RightClickBoxCenter(window, canvas);
        var menuBeforeUndo = canvas.ActiveClassMenu;
        Assert.NotNull(menuBeforeUndo);
        Assert.True(menuBeforeUndo!.IsOpen);
        Assert.True(vm.UndoCommand.CanExecute(null));

        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(vm.CurrentAnnotations);
        Assert.Null(canvas.ActiveClassMenu);
        Assert.False(menuBeforeUndo.IsOpen);

        vm.MarkProjectClean();
        window.Close();
    }

    [AvaloniaFact]
    public async Task ChangeAnnotationClass_ignores_foreign_and_detached_annotations()
    {
        using var scope = new TestFileSystemScope();
        var first = InMemoryFileSystem.PreparePath(scope.FileSystem, "first.png");
        var second = InMemoryFileSystem.PreparePath(scope.FileSystem, "second.png");
        scope.FileSystem.File.WriteAllBytes(first, TinyPng);
        scope.FileSystem.File.WriteAllBytes(second, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService());
        vm.AddImages([first, second]);
        await vm.WaitForImageLoadAsync();
        vm.AddClassCommand.Execute(null);
        vm.SelectedClassId = 0;

        var firstAnn = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        };
        vm.CommitAnnotation(firstAnn);

        vm.SelectedRow = vm.ImageRows[1];
        await vm.WaitForImageLoadAsync();
        var secondAnn = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.3, Y = 0.3, Width = 0.2, Height = 0.2 },
        };
        vm.CommitAnnotation(secondAnn);
        vm.MarkProjectClean();
        vm.SelectedAnnotation = secondAnn;
        vm.SelectedClassId = 0;

        // 1. Foreign annotation (belongs to first image while second image is selected).
        vm.ChangeAnnotationClass(firstAnn, 1);
        Assert.Equal(0, firstAnn.ClassId);
        Assert.Equal(0, vm.SelectedClassId);
        Assert.Same(secondAnn, vm.SelectedAnnotation);
        Assert.False(vm.IsDirty);

        // Even matching the target classId must not select a foreign annotation.
        vm.ChangeAnnotationClass(firstAnn, 0);
        Assert.Same(secondAnn, vm.SelectedAnnotation);
        Assert.False(vm.IsDirty);

        // 2. Detached annotation after Undo (and after Undo + Redo materializes fresh instances).
        vm.UndoCommand.Execute(null);
        Assert.Empty(vm.CurrentAnnotations);
        Assert.True(vm.RedoCommand.CanExecute(null));

        vm.ChangeAnnotationClass(secondAnn, 1);
        Assert.Equal(0, secondAnn.ClassId);
        Assert.Null(vm.SelectedAnnotation);
        Assert.Empty(vm.CurrentAnnotations);
        Assert.True(vm.RedoCommand.CanExecute(null));

        vm.RedoCommand.Execute(null);
        Assert.Single(vm.CurrentAnnotations);
        var rematerialized = vm.CurrentAnnotations[0];
        Assert.NotSame(secondAnn, rematerialized);

        vm.SelectedAnnotation = null;
        vm.ChangeAnnotationClass(secondAnn, 1);
        Assert.Equal(0, secondAnn.ClassId);
        Assert.Equal(0, rematerialized.ClassId);
        Assert.Null(vm.SelectedAnnotation);

        vm.MarkProjectClean();
    }

    private static (Window Window, AnnotationCanvas Canvas, List<Annotation> Created) ShowPolygonCanvas(Bitmap bitmap)
    {
        var created = new List<Annotation>();
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Polygon,
            Annotations = new ObservableCollection<Annotation>(),
            LabelClasses = new ObservableCollection<LabelClass>
            {
                new() { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" },
                new() { Id = 1, Name = "dog", ColorArgb = "#FF81C784" },
            },
        };
        canvas.AnnotationCreated += (_, ann) => created.Add(ann);
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, canvas, created);
    }

    private static void PlacePolygonVertices(Window window, params Point[] points)
    {
        foreach (var pt in points)
        {
            window.MouseDown(pt, MouseButton.Left);
            window.MouseUp(pt, MouseButton.Left);
        }

        Dispatcher.UIThread.RunJobs();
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
