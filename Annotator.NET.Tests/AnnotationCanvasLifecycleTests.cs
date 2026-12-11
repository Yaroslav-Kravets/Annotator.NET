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
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

public class AnnotationCanvasLifecycleTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public void Annotations_collection_mutation_invalidates_canvas_until_replaced_or_detached()
    {
        var first = new ObservableCollection<Annotation>();
        var second = new ObservableCollection<Annotation>();
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Annotations = first,
        };
        var invalidations = 0;
        canvas.VisualInvalidated += (_, _) => invalidations++;

        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        invalidations = 0;
        first.Add(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        });
        Assert.Equal(1, invalidations);

        first.Clear();
        Assert.Equal(2, invalidations);

        canvas.Annotations = second;
        invalidations = 0;
        first.Add(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.2, Height = 0.2 },
        });
        Assert.Equal(0, invalidations);

        second.Add(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.3, Y = 0.3, Width = 0.2, Height = 0.2 },
        });
        Assert.Equal(1, invalidations);

        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        invalidations = 0;
        second.Clear();
        Assert.Equal(0, invalidations);

        window.Content = canvas;
        Dispatcher.UIThread.RunJobs();
        invalidations = 0;
        second.Add(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.4, Y = 0.4, Width = 0.2, Height = 0.2 },
        });
        Assert.Equal(1, invalidations);

        window.Close();
    }

    [AvaloniaFact]
    public void Marching_ants_starts_on_box_drag_and_stops_on_release()
    {
        using var bitmap = DecodeTinyBitmap();
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Box,
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.IsMarchingAntsRunning);

        window.MouseDown(new Point(50, 50), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.IsMarchingAntsRunning);

        window.MouseUp(new Point(120, 120), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.IsMarchingAntsRunning);

        window.Close();
    }

    [AvaloniaFact]
    public void Detach_from_visual_tree_stops_active_marching_ants_timer()
    {
        using var bitmap = DecodeTinyBitmap();
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Polygon,
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(50, 50), MouseButton.Left);
        window.MouseUp(new Point(50, 50), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.IsMarchingAntsRunning);

        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.IsMarchingAntsRunning);

        window.Close();
    }

    [AvaloniaFact]
    public void Switching_tool_stops_active_marching_ants_timer()
    {
        using var bitmap = DecodeTinyBitmap();
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Polygon,
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(50, 50), MouseButton.Left);
        window.MouseUp(new Point(50, 50), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.IsMarchingAntsRunning);

        canvas.Tool = EditorTool.Select;
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.IsMarchingAntsRunning);

        window.Close();
    }

    [AvaloniaFact]
    public async Task Selection_stays_two_way_synchronized_after_canvas_click()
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
        var first = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.25, Height = 0.25 },
        };
        var second = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.6, Y = 0.6, Width = 0.25, Height = 0.25 },
        };
        vm.CommitAnnotation(first);
        vm.CommitAnnotation(second);
        vm.CurrentTool = EditorTool.Select;
        Dispatcher.UIThread.RunJobs();

        var canvas = window.FindControl<AnnotationCanvas>("Canvas");
        Assert.NotNull(canvas);
        Assert.Null(canvas!.SelectedAnnotation);

        var side = Math.Min(canvas.Bounds.Width, canvas.Bounds.Height);
        var imgX = (canvas.Bounds.Width - side) / 2;
        var imgY = (canvas.Bounds.Height - side) / 2;
        var clickInCanvas = new Point(imgX + (0.225 * side), imgY + (0.225 * side));
        var clickInWindow = canvas.TranslatePoint(clickInCanvas, window);
        Assert.True(clickInWindow.HasValue);

        window.MouseDown(clickInWindow!.Value, MouseButton.Left);
        window.MouseUp(clickInWindow.Value, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(first, canvas.SelectedAnnotation);
        Assert.Same(first, vm.SelectedAnnotation);

        var annotationsList = window.GetVisualDescendants().OfType<ListBox>()
            .First(lb => ReferenceEquals(lb.ItemsSource, vm.CurrentAnnotations));
        annotationsList.SelectedItem = second;
        Dispatcher.UIThread.RunJobs();
        Assert.Same(second, vm.SelectedAnnotation);
        Assert.Same(second, canvas.SelectedAnnotation);

        vm.ChangeAnnotationClass(second, vm.Classes[0].Id);
        Dispatcher.UIThread.RunJobs();
        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(vm.SelectedAnnotation);
        Assert.Equal(second.Id, vm.SelectedAnnotation!.Id);
        Assert.Same(vm.SelectedAnnotation, canvas.SelectedAnnotation);

        await vm.DeleteSelectedAnnotationCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.SelectedAnnotation);
        Assert.Null(canvas.SelectedAnnotation);

        window.Close();
    }

    [AvaloniaFact]
    public void Dragging_box_clamps_within_image_bounds()
    {
        using var bitmap = DecodeTinyBitmap();
        var box = new NormalizedBox { X = 0.5, Y = 0.5, Width = 0.3, Height = 0.25 };
        var ann = new Annotation { Kind = AnnotationKind.Box, Box = box };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Select,
            Annotations = new ObservableCollection<Annotation> { ann },
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(130, 125), MouseButton.Left);
        window.MouseMove(new Point(280, 280));
        window.MouseUp(new Point(280, 280), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.InRange(box.X, 0.699, 0.701);
        Assert.InRange(box.Y, 0.749, 0.751);
        Assert.Equal(0.3, box.Width, 6);
        Assert.Equal(0.25, box.Height, 6);
        Assert.True(box.X + box.Width <= 1.0 + 1e-9);
        Assert.True(box.Y + box.Height <= 1.0 + 1e-9);

        window.MouseDown(new Point(170, 175), MouseButton.Left);
        window.MouseMove(new Point(-100, -100));
        window.MouseUp(new Point(-100, -100), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, box.X, 6);
        Assert.Equal(0, box.Y, 6);
        Assert.Equal(0.3, box.Width, 6);
        Assert.Equal(0.25, box.Height, 6);

        window.Close();
    }

    [AvaloniaFact]
    public void FinishPolygon_discards_zero_area_polygon_and_clears_open_state()
    {
        using var bitmap = DecodeTinyBitmap();
        var annotations = new ObservableCollection<Annotation>();
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Polygon,
            Annotations = annotations,
        };
        var created = 0;
        var openChanges = 0;
        canvas.AnnotationCreated += (_, _) => created++;
        canvas.OpenPolygonChanged += (_, _) => openChanges++;

        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var collinearPoints = new Point[] { new(60, 80), new(80, 80), new(100, 80) };
        foreach (var pt in collinearPoints)
        {
            window.MouseDown(pt, MouseButton.Left);
            window.MouseUp(pt, MouseButton.Left);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.HasOpenPolygon);
        Assert.True(canvas.IsMarchingAntsRunning);

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, created);
        Assert.Empty(annotations);
        Assert.False(canvas.HasOpenPolygon);
        Assert.False(canvas.IsMarchingAntsRunning);
        Assert.True(openChanges >= 2);

        window.Close();
    }

    [AvaloniaFact]
    public void Extents_remain_zero_when_canvas_bounds_are_zero()
    {
        using var bitmap = DecodeTinyBitmap();
        var canvas = new AnnotationCanvas
        {
            Width = 0,
            Height = 0,
            Image = bitmap,
        };

        Assert.Equal(0, canvas.HorizontalExtent);
        Assert.Equal(0, canvas.VerticalExtent);
        Assert.False(double.IsNaN(canvas.HorizontalExtent));
        Assert.False(double.IsNaN(canvas.VerticalExtent));
    }

    [AvaloniaFact]
    public void Non_left_mouse_buttons_do_not_draw_and_right_click_is_blocked_during_open_polygon()
    {
        using var bitmap = DecodeTinyBitmap();
        var existingBox = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.4, Height = 0.4 },
        };
        var annotations = new ObservableCollection<Annotation> { existingBox };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Box,
            Annotations = annotations,
        };
        var created = 0;
        var selections = 0;
        canvas.AnnotationCreated += (_, _) => created++;
        canvas.SelectionChanged += (_, _) => selections++;

        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(40, 40), MouseButton.XButton1);
        window.MouseMove(new Point(140, 140));
        window.MouseUp(new Point(140, 140), MouseButton.XButton1);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, created);
        Assert.False(canvas.IsMarchingAntsRunning);

        canvas.Tool = EditorTool.Polygon;
        window.MouseDown(new Point(140, 140), MouseButton.XButton2);
        window.MouseUp(new Point(140, 140), MouseButton.XButton2);
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.HasOpenPolygon);

        window.MouseDown(new Point(150, 150), MouseButton.Left);
        window.MouseUp(new Point(150, 150), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.HasOpenPolygon);

        selections = 0;
        window.MouseDown(new Point(60, 60), MouseButton.Right);
        window.MouseUp(new Point(60, 60), MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, selections);
        Assert.Null(canvas.SelectedAnnotation);

        window.Close();
    }

    [AvaloniaFact]
    public void Escape_and_tool_switch_rollback_active_box_drag_and_cancel_geometry_edit()
    {
        using var bitmap = DecodeTinyBitmap();
        var box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.3, Height = 0.3 };
        var ann = new Annotation { Kind = AnnotationKind.Box, Box = box };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Select,
            Annotations = new ObservableCollection<Annotation> { ann },
        };
        var edited = 0;
        var cancelled = 0;
        canvas.AnnotationEdited += (_, _) => edited++;
        canvas.AnnotationEditCancelled += (_, _) => cancelled++;

        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(70, 70), MouseButton.Left);
        window.MouseMove(new Point(130, 130));
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(0.2, box.X);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0.2, box.X, 6);
        Assert.Equal(0.2, box.Y, 6);
        Assert.Equal(0.3, box.Width, 6);
        Assert.Equal(0.3, box.Height, 6);
        Assert.Equal(0, edited);
        Assert.Equal(1, cancelled);

        window.MouseUp(new Point(130, 130), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseMove(new Point(160, 160));
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(0.3, box.Width);

        canvas.Tool = EditorTool.Box;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0.2, box.X, 6);
        Assert.Equal(0.2, box.Y, 6);
        Assert.Equal(0.3, box.Width, 6);
        Assert.Equal(0.3, box.Height, 6);
        Assert.Equal(0, edited);
        Assert.Equal(2, cancelled);

        window.Close();
    }

    [AvaloniaFact]
    public void Select_tool_ignores_invisible_handles_of_unselected_box_and_resizes_only_when_selected()
    {
        using var bitmap = DecodeTinyBitmap();
        var box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.3, Height = 0.3 };
        var ann = new Annotation { Kind = AnnotationKind.Box, Box = box };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Select,
            Annotations = new ObservableCollection<Annotation> { ann },
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Click just outside the unselected box's top-left corner (40, 40), within HandleHitRadius (8px).
        window.MouseDown(new Point(36, 36), MouseButton.Left);
        window.MouseMove(new Point(20, 20));
        window.MouseUp(new Point(20, 20), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(canvas.SelectedAnnotation);
        Assert.Equal(0.2, box.X, 6);
        Assert.Equal(0.2, box.Y, 6);
        Assert.Equal(0.3, box.Width, 6);
        Assert.Equal(0.3, box.Height, 6);

        // Click inside the unselected box within HandleHitRadius of its top-left corner (40, 40) and drag:
        // should select and move the box rather than resizing it.
        window.MouseDown(new Point(42, 42), MouseButton.Left);
        window.MouseMove(new Point(62, 62));
        window.MouseUp(new Point(62, 62), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(ann, canvas.SelectedAnnotation);
        Assert.Equal(0.3, box.X, 6);
        Assert.Equal(0.3, box.Y, 6);
        Assert.Equal(0.3, box.Width, 6);
        Assert.Equal(0.3, box.Height, 6);

        // Now that the box is selected, dragging its bottom-right corner handle (120, 120) resizes it.
        window.MouseDown(new Point(120, 120), MouseButton.Left);
        window.MouseMove(new Point(140, 140));
        window.MouseUp(new Point(140, 140), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0.3, box.X, 6);
        Assert.Equal(0.3, box.Y, 6);
        Assert.Equal(0.4, box.Width, 6);
        Assert.Equal(0.4, box.Height, 6);

        window.Close();
    }

    [AvaloniaFact]
    public void Vertex_drag_that_collapses_polygon_restores_geometry_and_cancels_edit_on_release()
    {
        using var bitmap = DecodeTinyBitmap();
        var originalPoints = new List<double> { 0.5, 0.5, 0.7, 0.5, 0.6, 0.7 };
        var polygon = new Annotation
        {
            Kind = AnnotationKind.Polygon,
            PolygonPoints = new List<double>(originalPoints),
        };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Select,
            Annotations = new ObservableCollection<Annotation> { polygon },
            SelectedAnnotation = polygon,
        };
        var edited = 0;
        var cancelled = 0;
        canvas.AnnotationEdited += (_, _) => edited++;
        canvas.AnnotationEditCancelled += (_, _) => cancelled++;

        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(140, 100), MouseButton.Left);
        window.MouseMove(new Point(100, 100));
        window.MouseUp(new Point(100, 100), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(originalPoints, polygon.PolygonPoints);
        Assert.Equal(0, edited);
        Assert.Equal(1, cancelled);

        window.Close();
    }

    [AvaloniaFact]
    public void Select_tool_ignores_invisible_handles_of_unselected_polygon_and_prefers_selected_handle()
    {
        using var bitmap = DecodeTinyBitmap();
        var selectedBox = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.3, Height = 0.3 };
        var selectedAnn = new Annotation { Kind = AnnotationKind.Box, Box = selectedBox };
        var polygon = new Annotation
        {
            Kind = AnnotationKind.Polygon,
            PolygonPoints = new List<double> { 0.5, 0.5, 0.7, 0.5, 0.6, 0.7 },
        };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Select,
            Annotations = new ObservableCollection<Annotation> { selectedAnn, polygon },
            SelectedAnnotation = selectedAnn,
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Selected box bottom-right corner and unselected polygon first vertex both sit at (100, 100).
        // Dragging there must resize the selected box, not warp the unselected polygon later in the list.
        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseMove(new Point(110, 110));
        window.MouseUp(new Point(110, 110), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(selectedAnn, canvas.SelectedAnnotation);
        Assert.Equal(0.35, selectedBox.Width, 6);
        Assert.Equal(0.35, selectedBox.Height, 6);
        Assert.Equal(0.5, polygon.PolygonPoints[0], 6);
        Assert.Equal(0.5, polygon.PolygonPoints[1], 6);

        // Clicking an unselected polygon vertex at (140, 100) and dragging moves the whole polygon rigidly.
        window.MouseDown(new Point(140, 100), MouseButton.Left);
        window.MouseMove(new Point(160, 120));
        window.MouseUp(new Point(160, 120), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(polygon, canvas.SelectedAnnotation);
        Assert.Equal(0.6, polygon.PolygonPoints[0], 6);
        Assert.Equal(0.6, polygon.PolygonPoints[1], 6);
        Assert.Equal(0.8, polygon.PolygonPoints[2], 6);
        Assert.Equal(0.6, polygon.PolygonPoints[3], 6);
        Assert.Equal(0.7, polygon.PolygonPoints[4], 6);
        Assert.Equal(0.8, polygon.PolygonPoints[5], 6);

        // Now that the polygon is selected, dragging its vertex at (160, 120) edits only that vertex.
        window.MouseDown(new Point(160, 120), MouseButton.Left);
        window.MouseMove(new Point(180, 120));
        window.MouseUp(new Point(180, 120), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0.6, polygon.PolygonPoints[0], 6);
        Assert.Equal(0.6, polygon.PolygonPoints[1], 6);
        Assert.Equal(0.9, polygon.PolygonPoints[2], 6);
        Assert.Equal(0.6, polygon.PolygonPoints[3], 6);
        Assert.Equal(0.7, polygon.PolygonPoints[4], 6);
        Assert.Equal(0.8, polygon.PolygonPoints[5], 6);

        window.Close();
    }

    [AvaloniaFact]
    public void Right_click_is_blocked_during_active_drag()
    {
        using var bitmap = DecodeTinyBitmap();
        var box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.3, Height = 0.3 };
        var ann1 = new Annotation { Kind = AnnotationKind.Box, Box = box };
        var ann2 = new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.6, Y = 0.6, Width = 0.3, Height = 0.3 },
        };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Select,
            Annotations = new ObservableCollection<Annotation> { ann1, ann2 },
            LabelClasses = new ObservableCollection<LabelClass>
            {
                new() { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" },
            },
        };
        var selections = 0;
        canvas.SelectionChanged += (_, _) => selections++;

        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(70, 70), MouseButton.Left);
        window.MouseMove(new Point(90, 90));
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasActiveDrag);
        Assert.Same(ann1, canvas.SelectedAnnotation);
        selections = 0;

        window.MouseDown(new Point(150, 150), MouseButton.Right, RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(150, 150), MouseButton.Right, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, selections);
        Assert.Same(ann1, canvas.SelectedAnnotation);
        Assert.True(canvas.HasActiveDrag);

        window.MouseUp(new Point(90, 90), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.HasActiveDrag);
        Assert.Equal(0.6, box.X, 6);
        Assert.Equal(0.6, box.Y, 6);

        window.Close();
    }

    [AvaloniaFact]
    public void ResetZoom_releases_middle_button_pan_capture()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas) = ShowZoomedCanvas(bitmap);

        window.MouseDown(new Point(100, 100), MouseButton.Middle);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.IsPanPointerCaptured);

        canvas.ResetZoom();
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.IsPanPointerCaptured);

        window.Close();
    }

    [AvaloniaFact]
    public void Image_change_releases_middle_button_pan_capture()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas) = ShowZoomedCanvas(bitmap);

        window.MouseDown(new Point(100, 100), MouseButton.Middle);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.IsPanPointerCaptured);

        canvas.Image = null;
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.IsPanPointerCaptured);

        window.Close();
    }

    [AvaloniaFact]
    public void Detach_cancels_active_drag_and_releases_pointer_capture()
    {
        using var bitmap = DecodeTinyBitmap();
        var box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.3, Height = 0.3 };
        var ann = new Annotation { Kind = AnnotationKind.Box, Box = box };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Select,
            Annotations = new ObservableCollection<Annotation> { ann },
        };
        var cancelled = 0;
        canvas.AnnotationEditCancelled += (_, _) => cancelled++;

        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(70, 70), MouseButton.Left);
        window.MouseMove(new Point(130, 130));
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasActiveDrag);
        Assert.True(canvas.IsDragPointerCaptured);
        Assert.NotEqual(0.2, box.X);

        window.Content = null;
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.HasActiveDrag);
        Assert.False(canvas.IsDragPointerCaptured);
        Assert.Equal(1, cancelled);
        Assert.Equal(0.2, box.X, 6);
        Assert.Equal(0.2, box.Y, 6);
        Assert.Equal(0.3, box.Width, 6);
        Assert.Equal(0.3, box.Height, 6);

        window.Close();
    }

    [AvaloniaFact]
    public void Middle_press_during_drag_does_not_start_pan()
    {
        using var bitmap = DecodeTinyBitmap();
        var box = new NormalizedBox { X = 0.45, Y = 0.45, Width = 0.1, Height = 0.1 };
        var ann = new Annotation { Kind = AnnotationKind.Box, Box = box };
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Select,
            Annotations = new ObservableCollection<Annotation> { ann },
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        canvas.SetZoom(4);
        Dispatcher.UIThread.RunJobs();

        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseMove(new Point(120, 120));
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasActiveDrag);
        Assert.True(canvas.IsDragPointerCaptured);
        var movedX = box.X;

        window.MouseDown(new Point(120, 120), MouseButton.Middle, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasActiveDrag);
        Assert.True(canvas.IsDragPointerCaptured);
        Assert.False(canvas.IsPanPointerCaptured);
        Assert.Equal(movedX, box.X);

        window.Close();
    }

    [AvaloniaFact]
    public void Left_press_during_pan_does_not_start_drag()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas) = ShowZoomedCanvas(bitmap);

        window.MouseDown(new Point(100, 100), MouseButton.Middle);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.IsPanPointerCaptured);

        window.MouseDown(new Point(120, 120), MouseButton.Left, RawInputModifiers.MiddleMouseButton);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.HasActiveDrag);
        Assert.False(canvas.IsDragPointerCaptured);
        Assert.True(canvas.IsPanPointerCaptured);

        window.Close();
    }

    [AvaloniaFact]
    public void Detach_closes_open_class_context_menu()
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

        window.Content = null;
        Dispatcher.UIThread.RunJobs();

        Assert.Null(canvas.ActiveClassMenu);
        Assert.False(menu.IsOpen);

        window.Close();
    }

    [AvaloniaFact]
    public void Detached_canvas_does_not_observe_collection_changes_until_attached()
    {
        var annotations = new ObservableCollection<Annotation>();
        var classes = new ObservableCollection<LabelClass>();
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Annotations = annotations,
            LabelClasses = classes,
        };
        var invalidations = 0;
        canvas.VisualInvalidated += (_, _) => invalidations++;

        annotations.Add(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        });
        classes.Add(new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" });
        Assert.Equal(0, invalidations);

        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        invalidations = 0;
        annotations.Add(new Annotation
        {
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.3, Y = 0.3, Width = 0.2, Height = 0.2 },
        });
        classes.Add(new LabelClass { Id = 1, Name = "dog", ColorArgb = "#FF81C784" });
        Assert.Equal(2, invalidations);

        window.Close();
    }

    private static (Window Window, AnnotationCanvas Canvas) ShowZoomedCanvas(Bitmap bitmap)
    {
        var canvas = new AnnotationCanvas
        {
            Width = 200,
            Height = 200,
            Image = bitmap,
            Tool = EditorTool.Box,
        };
        var window = new Window { Width = 200, Height = 200, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        canvas.SetZoom(4);
        Dispatcher.UIThread.RunJobs();
        return (window, canvas);
    }

    private static Bitmap DecodeTinyBitmap()
    {
        using var ms = new MemoryStream(TinyPng);
        return new Bitmap(ms);
    }
}
