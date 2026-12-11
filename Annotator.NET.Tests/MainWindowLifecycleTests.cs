// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.ViewModels;
using Annotator.NET.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Xunit;

public class MainWindowLifecycleTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task Repeated_Loaded_does_not_duplicate_handlers_or_overwrite_services()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "sample.png");
        scope.FileSystem.File.WriteAllBytes(imagePath, TinyPng);

        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var customSaveCalls = 0;
        var customDialogs = new StubFileDialogService
        {
            SaveProjectPath = () =>
            {
                customSaveCalls++;
                return null;
            },
        };
        var customUi = new StubUserInteractionService();
        vm.AttachServices(customDialogs, customUi);
        Func<bool> customSwitch = () => true;
        vm.AllowImageSwitch = customSwitch;

        window.RaiseEvent(new RoutedEventArgs(Control.LoadedEvent));
        window.RaiseEvent(new RoutedEventArgs(Control.LoadedEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Same(customSwitch, vm.AllowImageSwitch);

        await vm.SaveProjectAsCommand.ExecuteAsync(null);
        Assert.Equal(1, customSaveCalls);

        vm.AddImages([imagePath]);
        await vm.WaitForImageLoadAsync();
        Dispatcher.UIThread.RunJobs();

        var canvas = window.FindControl<AnnotationCanvas>("Canvas");
        Assert.NotNull(canvas);

        var startPt = ToWindowPoint(canvas!, window, 0.2, 0.2);
        var endPt = ToWindowPoint(canvas!, window, 0.6, 0.6);
        window.MouseDown(startPt, MouseButton.Left);
        window.MouseMove(endPt);
        window.MouseUp(endPt, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Single(vm.SelectedRow!.Item.Annotations);

        vm.ShowManualCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.OwnedWindows);
        window.OwnedWindows[0].Close();
        Dispatcher.UIThread.RunJobs();

        vm.EditClassesCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.OwnedWindows);
        window.OwnedWindows[0].Close();
        Dispatcher.UIThread.RunJobs();

        vm.MarkProjectClean();
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task Closing_MainWindow_detaches_vm_handlers_callbacks_and_services()
    {
        using var scope = new TestFileSystemScope();
        using var vm = new MainViewModel(scope.FileSystem);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(vm.AllowImageSwitch);

        vm.AddClassCommand.Execute(null);
        Assert.True(vm.IsDirty);
        vm.MarkProjectClean();

        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.Null(vm.AllowImageSwitch);

        // Detached services ensure ShowManual, EditClasses, SaveProjectAs, and dirty confirmation do not touch the closed window.
        vm.ShowManualCommand.Execute(null);
        vm.EditClassesCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);

        vm.AddClassCommand.Execute(null);
        Assert.True(vm.IsDirty);
        Assert.True(await vm.ConfirmDiscardOrSaveAsync("After close"));

        await vm.SaveProjectAsCommand.ExecuteAsync(null);
        Assert.Null(vm.ProjectFilePath);
    }

    [AvaloniaFact]
    public void Swapping_DataContext_after_load_detaches_previous_vm_and_attaches_new_vm()
    {
        using var scope = new TestFileSystemScope();
        using var firstVm = new MainViewModel(scope.FileSystem);
        using var secondVm = new MainViewModel(scope.FileSystem);

        var window = new MainWindow { DataContext = firstVm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(firstVm.AllowImageSwitch);
        Assert.Null(secondVm.AllowImageSwitch);

        window.DataContext = secondVm;
        Dispatcher.UIThread.RunJobs();

        Assert.Null(firstVm.AllowImageSwitch);
        Assert.NotNull(secondVm.AllowImageSwitch);

        firstVm.ShowManualCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);

        secondVm.ShowManualCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.OwnedWindows);
        window.OwnedWindows[0].Close();
        Dispatcher.UIThread.RunJobs();

        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(secondVm.AllowImageSwitch);
    }

    private static Point ToWindowPoint(AnnotationCanvas canvas, Window window, double nx, double ny)
    {
        var side = Math.Min(canvas.Bounds.Width, canvas.Bounds.Height);
        var imgX = (canvas.Bounds.Width - side) / 2;
        var imgY = (canvas.Bounds.Height - side) / 2;
        var pt = new Point(imgX + (nx * side), imgY + (ny * side));
        return canvas.TranslatePoint(pt, window)!.Value;
    }
}
