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
        using var scope = new AppIoTestScope();
        var imagePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "sample.png");
        scope.FileSystem.File.WriteAllBytes(imagePath, TinyPng);

        using var vm = new MainViewModel();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(new StubFileDialogService(), new StubUserInteractionService { ConfirmResult = true });
        vm.AddImages([imagePath]);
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

    private static Bitmap DecodeTinyBitmap()
    {
        using var ms = new MemoryStream(TinyPng);
        return new Bitmap(ms);
    }
}
