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
using Annotator.NET.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

public class MainWindowShortcutTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task Ctrl_V_does_not_switch_tool_and_unmodified_V_switches_when_allowed()
    {
        using var scope = new TestFileSystemScope();
        var img = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([img]);
        await vm.WaitForImageLoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(EditorTool.Box, vm.CurrentTool);

        window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(EditorTool.Box, vm.CurrentTool);

        window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(EditorTool.Select, vm.CurrentTool);

        vm.MarkProjectClean();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ctrl_S_and_F1_respect_CanExecute_and_fire_once()
    {
        using var scope = new TestFileSystemScope();
        var savePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "saved.annotator.json");
        var savePromptCalls = 0;
        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService
            {
                SaveProjectPath = () =>
                {
                    savePromptCalls++;
                    return savePath;
                },
            },
            new StubUserInteractionService());

        var manualRequests = 0;
        vm.ShowManualRequested += (_, _) => manualRequests++;

        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, savePromptCalls);

        vm.AddClassCommand.Execute(null);
        vm.AllowImageSwitch = () => false;
        vm.RefreshImageSwitchLock();

        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, savePromptCalls);
        Assert.Equal(0, manualRequests);

        vm.AllowImageSwitch = () => true;
        vm.RefreshImageSwitchLock();

        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        if (vm.SaveProjectCommand.ExecutionTask is { } saveTask)
        {
            await saveTask;
        }

        Dispatcher.UIThread.RunJobs();
        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, savePromptCalls);
        Assert.Equal(1, manualRequests);
        Assert.False(vm.IsDirty);

        window.Close();
    }

    [AvaloniaFact]
    public async Task Left_right_respect_CanStepImage_and_ZoomSlider_focus()
    {
        using var scope = new TestFileSystemScope();
        var first = WriteFakePng(scope.FileSystem);
        var second = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([first]);
        await vm.WaitForImageLoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(first, vm.SelectedRow!.Item.AbsolutePath);

        vm.AddImages([second]);
        vm.SelectedRow = vm.ImageRows[0];
        await vm.WaitForImageLoadAsync();
        Dispatcher.UIThread.RunJobs();

        var slider = window.FindControl<Slider>("ZoomSlider");
        Assert.NotNull(slider);
        slider!.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(slider.IsKeyboardFocusWithin);

        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(first, vm.SelectedRow.Item.AbsolutePath);

        var editClassesButton = window.GetVisualDescendants().OfType<Button>()
            .First(b => Equals(b.Content, "Edit classes..."));
        editClassesButton.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False(slider.IsKeyboardFocusWithin);
        Assert.True(editClassesButton.IsFocused);

        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        await vm.WaitForImageLoadAsync();
        Assert.Equal(second, vm.SelectedRow.Item.AbsolutePath);

        vm.AllowImageSwitch = () => false;
        vm.RefreshImageSwitchLock();
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(second, vm.SelectedRow.Item.AbsolutePath);

        vm.MarkProjectClean();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ctrl_Shift_S_triggers_SaveProjectAs_even_when_clean_and_respects_lock()
    {
        using var scope = new TestFileSystemScope();
        var saveAsPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "copy.annotator.json");
        var savePromptCalls = 0;
        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService
            {
                SaveProjectPath = () =>
                {
                    savePromptCalls++;
                    return saveAsPath;
                },
            },
            new StubUserInteractionService());

        Assert.False(vm.IsDirty);
        vm.AllowImageSwitch = () => false;
        vm.RefreshImageSwitchLock();

        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control | RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, savePromptCalls);

        vm.AllowImageSwitch = () => true;
        vm.RefreshImageSwitchLock();

        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control | RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        if (vm.SaveProjectAsCommand.ExecutionTask is { } saveAsTask)
        {
            await saveAsTask;
        }

        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, savePromptCalls);
        Assert.Equal(saveAsPath, vm.ProjectFilePath);
        Assert.True(scope.FileSystem.File.Exists(saveAsPath));

        window.Close();
    }

    [AvaloniaFact]
    public async Task Shortcuts_are_blocked_during_active_box_drag_and_work_after_release()
    {
        using var scope = new TestFileSystemScope();
        var first = WriteFakePng(scope.FileSystem);
        var second = WriteFakePng(scope.FileSystem);
        var savePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "drag-blocked.annotator.json");
        var savePromptCalls = 0;

        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService
            {
                SaveProjectPath = () =>
                {
                    savePromptCalls++;
                    return savePath;
                },
            },
            new StubUserInteractionService { ConfirmResult = true });
        vm.AddImages([first, second]);
        await vm.WaitForImageLoadAsync();

        var box = new NormalizedBox { X = 0.2, Y = 0.2, Width = 0.3, Height = 0.3 };
        vm.CommitAnnotation(new Annotation { Kind = AnnotationKind.Box, Box = box });
        vm.CurrentTool = EditorTool.Select;
        Dispatcher.UIThread.RunJobs();

        var canvas = window.FindControl<AnnotationCanvas>("Canvas");
        Assert.NotNull(canvas);

        var startPt = ToWindowPoint(canvas!, window, 0.35, 0.35);
        var movePt = ToWindowPoint(canvas, window, 0.55, 0.55);

        window.MouseDown(startPt, MouseButton.Left);
        window.MouseMove(movePt);
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasActiveDrag);
        Assert.True(box.X > 0.35);

        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control | RawInputModifiers.Shift);
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, savePromptCalls);
        Assert.Single(vm.SelectedRow!.Item.Annotations);
        Assert.Equal(first, vm.SelectedRow.Item.AbsolutePath);
        Assert.Equal(EditorTool.Select, vm.CurrentTool);
        Assert.False(vm.History.CanRedo);

        window.MouseUp(movePt, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.HasActiveDrag);
        Assert.InRange(box.X, 0.39, 0.41);
        Assert.True(vm.UndoCommand.CanExecute(null));
        Assert.True(vm.SaveProjectCommand.CanExecute(null));

        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();

        Assert.InRange(vm.SelectedRow.Item.Annotations[0].Box!.X, 0.19, 0.21);
        Assert.True(vm.RedoCommand.CanExecute(null));

        vm.MarkProjectClean();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ctrl_S_mid_collapsed_polygon_drag_does_not_save_and_escape_restores_clean_state()
    {
        using var scope = new TestFileSystemScope();
        var img = WriteFakePng(scope.FileSystem);
        var savePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "poly-drag.annotator.json");

        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        vm.AttachServices(
            new StubFileDialogService { SaveProjectPath = () => savePath },
            new StubUserInteractionService());
        vm.AddImages([img]);
        await vm.WaitForImageLoadAsync();

        var originalPoints = new List<double> { 0.2, 0.2, 0.6, 0.2, 0.4, 0.6 };
        var polygon = new Annotation
        {
            Kind = AnnotationKind.Polygon,
            PolygonPoints = new List<double>(originalPoints),
        };
        vm.CommitAnnotation(polygon);
        await vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.False(vm.IsDirty);

        vm.CurrentTool = EditorTool.Select;
        vm.SelectAnnotation(polygon);
        Dispatcher.UIThread.RunJobs();

        var canvas = window.FindControl<AnnotationCanvas>("Canvas");
        Assert.NotNull(canvas);

        var vertexPt = ToWindowPoint(canvas!, window, 0.6, 0.2);
        var collapsePt = ToWindowPoint(canvas, window, 0.2, 0.2);

        window.MouseDown(vertexPt, MouseButton.Left);
        window.MouseMove(collapsePt);
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.HasActiveDrag);
        Assert.True(YoloFormat.ComputePolygonArea(polygon.PolygonPoints) < YoloFormat.MinPolygonArea);

        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control | RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();

        var (diskProject, _) = ProjectStore.Load(scope.FileSystem, savePath);
        Assert.Equal(originalPoints, diskProject.Images[0].Annotations[0].PolygonPoints);
        Assert.False(vm.IsDirty);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(collapsePt, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.False(canvas.HasActiveDrag);
        Assert.Equal(originalPoints, polygon.PolygonPoints);
        Assert.False(vm.IsDirty);

        window.Close();
    }

    [AvaloniaFact]
    public async Task Polygon_keys_work_when_focus_leaves_the_canvas()
    {
        using var scope = new TestFileSystemScope();
        var img = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([img]);
        await vm.WaitForImageLoadAsync();
        vm.AddClassCommand.Execute(null);
        vm.CurrentTool = EditorTool.Polygon;

        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var canvas = window.FindControl<AnnotationCanvas>("Canvas");
        Assert.NotNull(canvas);
        var classList = window.GetVisualDescendants().OfType<ListBox>()
            .First(list => ReferenceEquals(list.ItemsSource, vm.Classes));
        var slider = window.FindControl<Slider>("ZoomSlider");
        Assert.NotNull(slider);

        ClickNormalized(window, canvas!, 0.2, 0.25);
        ClickNormalized(window, canvas, 0.75, 0.3);
        Assert.True(canvas.HasOpenPolygon);

        var classItem = classList.ContainerFromIndex(0) as Control;
        Assert.NotNull(classItem);
        classItem!.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(classList.IsKeyboardFocusWithin);
        Assert.False(canvas.IsKeyboardFocusWithin);

        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.HasOpenPolygon);

        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.HasOpenPolygon);
        Assert.Empty(vm.CurrentAnnotations);

        ClickNormalized(window, canvas, 0.2, 0.25);
        ClickNormalized(window, canvas, 0.75, 0.3);
        ClickNormalized(window, canvas, 0.45, 0.8);
        Assert.True(canvas.HasOpenPolygon);

        slider!.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(slider.IsKeyboardFocusWithin);
        Assert.False(canvas.IsKeyboardFocusWithin);

        window.KeyPress(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.HasOpenPolygon);
        Assert.Empty(vm.CurrentAnnotations);

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.HasOpenPolygon);
        Assert.Single(vm.CurrentAnnotations);

        canvas.ActiveClassMenu?.Close();
        Dispatcher.UIThread.RunJobs();

        ClickNormalized(window, canvas, 0.25, 0.3);
        ClickNormalized(window, canvas, 0.7, 0.35);
        ClickNormalized(window, canvas, 0.4, 0.75);
        Assert.True(canvas.HasOpenPolygon);

        slider.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.IsKeyboardFocusWithin);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.HasOpenPolygon);
        Assert.Single(vm.CurrentAnnotations);

        vm.MarkProjectClean();
        window.Close();
    }

    private static void ClickNormalized(Window window, AnnotationCanvas canvas, double nx, double ny)
    {
        var pt = ToWindowPoint(canvas, window, nx, ny);
        window.MouseDown(pt, MouseButton.Left);
        window.MouseUp(pt, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Point ToWindowPoint(AnnotationCanvas canvas, Window window, double nx, double ny)
    {
        var side = Math.Min(canvas.Bounds.Width, canvas.Bounds.Height);
        var imgX = (canvas.Bounds.Width - side) / 2;
        var imgY = (canvas.Bounds.Height - side) / 2;
        var pt = new Point(imgX + (nx * side), imgY + (ny * side));
        return canvas.TranslatePoint(pt, window)!.Value;
    }

    private static string WriteFakePng(MockFileSystem fs)
    {
        var path = InMemoryFileSystem.PreparePath(fs, "images", $"annotator-shortcut-{Guid.NewGuid():N}.png");
        fs.File.WriteAllBytes(path, TinyPng);
        return path;
    }
}
