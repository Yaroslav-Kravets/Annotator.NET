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

    private static string WriteFakePng(MockFileSystem fs)
    {
        var path = InMemoryFileSystem.PreparePath(fs, "images", $"annotator-shortcut-{Guid.NewGuid():N}.png");
        fs.File.WriteAllBytes(path, TinyPng);
        return path;
    }
}
