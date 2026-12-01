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

    private static Bitmap DecodeTinyBitmap()
    {
        using var ms = new MemoryStream(TinyPng);
        return new Bitmap(ms);
    }
}
