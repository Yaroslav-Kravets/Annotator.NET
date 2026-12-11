// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.Collections.ObjectModel;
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
using Xunit;

public class AnnotationCanvasEdgeTargetTests
{
    private const double CanvasWidth = 300;
    private const double CanvasHeight = 100;

    // 1×1 image fitted into 300×100: imageRect is (100, 0, 100, 100). x < 100 is letterbox.
    private const double ImageLeft = 100;

    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public void Letterbox_press_resizes_selected_edge_handle_and_ignores_unselected_handle()
    {
        using var bitmap = DecodeTinyBitmap();
        var box = new NormalizedBox { X = 0, Y = 0.4, Width = 0.4, Height = 0.2 };
        var ann = new Annotation { Kind = AnnotationKind.Box, Box = box };
        var (window, canvas) = ShowLetterboxed(bitmap, EditorTool.Select);
        canvas.Annotations = new ObservableCollection<Annotation> { ann };

        // Top-left handle sits on the image edge at (100, 40). 6px into the letterbox is inside HandleHitRadius (8).
        var outsideHandle = new Point(ImageLeft - 6, 40);
        window.MouseDown(outsideHandle, MouseButton.Left);
        window.MouseMove(new Point(120, 40));
        window.MouseUp(new Point(120, 40), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(canvas.SelectedAnnotation);
        Assert.Equal(0, box.X, 6);
        Assert.Equal(0.4, box.Y, 6);
        Assert.Equal(0.4, box.Width, 6);
        Assert.Equal(0.2, box.Height, 6);

        canvas.SelectedAnnotation = ann;
        window.MouseDown(outsideHandle, MouseButton.Left);
        window.MouseMove(new Point(120, 40));
        window.MouseUp(new Point(120, 40), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(ann, canvas.SelectedAnnotation);
        Assert.Equal(0.2, box.X, 6);
        Assert.Equal(0.4, box.Y, 6);
        Assert.Equal(0.2, box.Width, 6);
        Assert.Equal(0.2, box.Height, 6);

        window.Close();
    }

    [AvaloniaFact]
    public void Letterbox_press_with_box_tool_does_not_start_drag()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas) = ShowLetterboxed(bitmap, EditorTool.Box);

        window.MouseDown(new Point(ImageLeft - 6, 40), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.IsMarchingAntsRunning);
        Assert.False(canvas.HasActiveDrag);

        window.Close();
    }

    [AvaloniaFact]
    public void Letterbox_close_snap_finishes_polygon_and_farther_click_does_not()
    {
        using var bitmap = DecodeTinyBitmap();
        var (window, canvas) = ShowLetterboxed(bitmap, EditorTool.Polygon);
        var created = new List<Annotation>();
        canvas.AnnotationCreated += (_, ann) => created.Add(ann);

        // First vertex on the left image edge. The other two stay inside the photo.
        Click(window, new Point(ImageLeft, 50));
        Click(window, new Point(160, 20));
        Click(window, new Point(160, 80));
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.HasOpenPolygon);

        // 10px into the letterbox is inside CloseSnapRadiusPixels (14); 20px is not.
        var closeSnap = new Point(ImageLeft - 10, 50);
        var beyondSnap = new Point(ImageLeft - 20, 50);

        window.MouseMove(closeSnap);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(closeSnap, canvas.PolygonCursor);

        window.MouseMove(beyondSnap);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(canvas.PolygonCursor);

        Click(window, beyondSnap);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.HasOpenPolygon);
        Assert.Empty(created);

        window.MouseMove(closeSnap);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(closeSnap, canvas.PolygonCursor);

        Click(window, closeSnap);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.HasOpenPolygon);
        var polygon = Assert.Single(created);
        Assert.Equal(6, polygon.PolygonPoints.Count);
        Assert.Equal(0, polygon.PolygonPoints[0], 6);
        Assert.Equal(0.5, polygon.PolygonPoints[1], 6);
        Assert.Equal(0.6, polygon.PolygonPoints[2], 6);
        Assert.Equal(0.2, polygon.PolygonPoints[3], 6);
        Assert.Equal(0.6, polygon.PolygonPoints[4], 6);
        Assert.Equal(0.8, polygon.PolygonPoints[5], 6);

        window.Close();
    }

    private static (Window Window, AnnotationCanvas Canvas) ShowLetterboxed(Bitmap bitmap, EditorTool tool)
    {
        var canvas = new AnnotationCanvas
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            Image = bitmap,
            Tool = tool,
        };
        var window = new Window { Width = CanvasWidth, Height = CanvasHeight, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, canvas);
    }

    private static void Click(Window window, Point point)
    {
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    private static Bitmap DecodeTinyBitmap()
    {
        using var ms = new MemoryStream(TinyPng);
        return new Bitmap(ms);
    }
}
