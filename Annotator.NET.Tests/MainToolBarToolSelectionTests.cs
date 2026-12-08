// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.IO.Abstractions.TestingHelpers;
using Annotator.NET.FileSystem.TestSupport;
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

public class MainToolBarToolSelectionTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task Clicking_the_active_tool_keeps_it_checked_and_other_tools_switch()
    {
        using var scope = new TestFileSystemScope();
        var img = WriteFakePng(scope.FileSystem);
        using var vm = new MainViewModel(scope.FileSystem);
        vm.AddImages([img]);
        await vm.WaitForImageLoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var box = FindTool(window, "Box (B)");
        var select = FindTool(window, "Select (V)");
        Assert.Equal(EditorTool.Box, vm.CurrentTool);
        Assert.Equal(true, box.IsChecked);
        Assert.NotEqual(true, select.IsChecked);

        Click(window, box);
        Assert.Equal(EditorTool.Box, vm.CurrentTool);
        Assert.Equal(true, box.IsChecked);

        Click(window, select);
        Assert.Equal(EditorTool.Select, vm.CurrentTool);
        Assert.Equal(true, select.IsChecked);
        Assert.NotEqual(true, box.IsChecked);

        window.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(EditorTool.Box, vm.CurrentTool);
        Assert.Equal(true, box.IsChecked);
        Assert.NotEqual(true, select.IsChecked);

        vm.MarkProjectClean();
        window.Close();
    }

    private static RadioButton FindTool(Window window, string tip)
    {
        return window.GetVisualDescendants().OfType<RadioButton>()
            .Single(button => Equals(ToolTip.GetTip(button), tip));
    }

    private static void Click(Window window, Control control)
    {
        Assert.True(control.Bounds.Width > 0);
        Assert.True(control.Bounds.Height > 0);
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        Assert.True(point.HasValue);
        window.MouseDown(point!.Value, MouseButton.Left);
        window.MouseUp(point.Value, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static string WriteFakePng(MockFileSystem fs)
    {
        var path = InMemoryFileSystem.PreparePath(fs, "images", $"annotator-toolbar-{Guid.NewGuid():N}.png");
        fs.File.WriteAllBytes(path, TinyPng);
        return path;
    }
}
