// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Annotator.NET.Services;
using Annotator.NET.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

public partial class MainWindow : Window
{
    private bool syncingView;
    private bool allowClose;
    private bool handlingClose;
    private bool closeAfterBusy;
    private MainViewModel? subscribedVm;
    private MenuItem? removeImageMenuItem;

    public MainWindow()
    {
        this.InitializeComponent();
        this.Title = AppBranding.DisplayName;
        this.Loaded += this.OnLoaded;
        this.Closed += this.OnClosed;
        this.Closing += this.OnClosing;
        this.KeyDown += this.OnKeyDown;
        this.Canvas.ViewTransformChanged += (_, _) => this.SyncViewControls();
        this.HorizontalScroll.ValueChanged += (_, e) => this.OnHorizontalScrollChanged(e.NewValue);
        this.VerticalScroll.ValueChanged += (_, e) => this.OnVerticalScrollChanged(e.NewValue);
        this.ZoomSlider.ValueChanged += (_, e) => this.OnZoomSliderChanged(e.NewValue);
        this.ImageList.PointerPressed += this.OnImageListPointerPressed;
        this.removeImageMenuItem = new MenuItem { Header = "Remove image..." };
        var imageListMenu = new ContextMenu
        {
            Items = { this.removeImageMenuItem },
        };
        imageListMenu.Opening += this.OnImageListContextMenuOpening;
        this.ImageList.ContextMenu = imageListMenu;
        this.SyncViewControls();
    }

    private void OnLoaded(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (this.DataContext is MainViewModel vm)
        {
            if (!ReferenceEquals(this.subscribedVm, vm))
            {
                if (this.subscribedVm is not null)
                {
                    this.subscribedVm.PropertyChanged -= this.OnViewModelPropertyChanged;
                }

                this.subscribedVm = vm;
                vm.PropertyChanged += this.OnViewModelPropertyChanged;
            }

            if (this.removeImageMenuItem is not null)
            {
                this.removeImageMenuItem.Command = vm.RemoveSelectedImageCommand;
            }

            vm.AllowImageSwitch = () => !this.Canvas.HasOpenPolygon;
            this.Canvas.OpenPolygonChanged += (_, _) => vm.RefreshImageSwitchLock();
            vm.AttachServices(new FileDialogService(this), new UserInteractionService(this));
            vm.ShowManualRequested += (_, _) =>
            {
                new HelpWindow(ManualContent.Load())
                {
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                }.ShowDialog(this);
            };
            vm.EditClassesRequested += async (_, _) =>
            {
                var dialog = new ClassEditorWindow(vm.Classes.ToList(), vm.AnnotationClassIds())
                {
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                };
                await dialog.ShowDialog(this);
                if (dialog.AcceptedClasses is { } classes)
                {
                    vm.ApplyEditedClasses(classes);
                }
            };
            this.Canvas.AnnotationCreated += (_, ann) => vm.CommitAnnotation(ann);
            this.Canvas.SelectionChanged += (_, ann) => vm.SelectAnnotation(ann);
            this.Canvas.AnnotationClassChanged += (_, e) =>
            {
                vm.ChangeAnnotationClass(e.Annotation, e.NewClassId);
                this.Canvas.InvalidateVisual();
            };
            this.Canvas.AnnotationEditBeginning += (_, _) => vm.BeginAnnotationEdit();
            this.Canvas.AnnotationEdited += (_, _) => vm.CommitAnnotationEdit();
            this.Canvas.AnnotationEditCancelled += (_, _) => vm.CancelAnnotationEdit();
        }
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (this.allowClose || this.DataContext is not MainViewModel vm)
        {
            return;
        }

        if (vm.IsBusy)
        {
            e.Cancel = true;
            if (this.closeAfterBusy)
            {
                vm.NotifyCloseBlockedWhileBusy(cancelling: true);
                return;
            }

            if (vm.CanCancelBusyOperation)
            {
                this.closeAfterBusy = true;
                vm.CancelBusyOperationCommand.Execute(null);
                vm.NotifyCloseBlockedWhileBusy(cancelling: true);
            }
            else
            {
                vm.NotifyCloseBlockedWhileBusy(cancelling: false);
            }

            return;
        }

        if (!vm.IsDirty)
        {
            return;
        }

        e.Cancel = true;
        if (this.handlingClose)
        {
            return;
        }

        this.handlingClose = true;
        try
        {
            if (await vm.ConfirmDiscardOrSaveAsync("Unsaved changes"))
            {
                this.allowClose = true;
                this.Close();
            }
        }
        finally
        {
            this.handlingClose = false;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (this.subscribedVm is not null)
        {
            this.subscribedVm.PropertyChanged -= this.OnViewModelPropertyChanged;
            this.subscribedVm = null;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsBusy)
            && this.subscribedVm is { IsBusy: false }
            && this.closeAfterBusy)
        {
            this.closeAfterBusy = false;
            Dispatcher.UIThread.Post(() => this.Close());
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (this.DataContext is not MainViewModel vm || vm.IsBusy)
        {
            return;
        }

        if (this.TryHandleToolShortcut(vm, e)
            || this.TryHandleControlShortcut(vm, e)
            || this.TryHandleNavigationShortcut(vm, e))
        {
            e.Handled = true;
        }
    }

    private bool TryHandleToolShortcut(MainViewModel vm, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Source is TextBox || !vm.HasCurrentImage || !vm.CanSwitchImage)
        {
            return false;
        }

        EditorTool? next = e.Key switch
        {
            Key.V => EditorTool.Select,
            Key.B => EditorTool.Box,
            Key.P => EditorTool.Polygon,
            _ => null,
        };
        if (next is not { } tool)
        {
            return false;
        }

        vm.CurrentTool = tool;
        return true;
    }

    private bool TryHandleControlShortcut(MainViewModel vm, KeyEventArgs e)
    {
        if (e.Source is TextBox || !e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return false;
        }

        if (e.Key == Key.Z && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            TryExecute(vm.RedoCommand);
            return true;
        }

        if (e.Key == Key.S && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            TryExecute(vm.SaveProjectAsCommand);
            return true;
        }

        if (e.KeyModifiers != KeyModifiers.Control)
        {
            return false;
        }

        switch (e.Key)
        {
            case Key.Z:
                TryExecute(vm.UndoCommand);
                return true;
            case Key.Y:
                TryExecute(vm.RedoCommand);
                return true;
            case Key.S:
                TryExecute(vm.SaveProjectCommand);
                return true;
            case Key.OemPlus or Key.Add:
                this.Canvas.ZoomIn();
                return true;
            case Key.OemMinus or Key.Subtract:
                this.Canvas.ZoomOut();
                return true;
            case Key.D0 or Key.NumPad0:
                this.Canvas.ResetZoom();
                return true;
            default:
                return false;
        }
    }

    private bool TryHandleNavigationShortcut(MainViewModel vm, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return false;
        }

        if (e.Key == Key.F1)
        {
            TryExecute(vm.ShowManualCommand);
            return true;
        }

        if (e.Source is TextBox)
        {
            return false;
        }

        if (e.Key == Key.Left && !this.ZoomSlider.IsKeyboardFocusWithin)
        {
            TryExecute(vm.PreviousImageCommand);
            return true;
        }

        if (e.Key == Key.Right && !this.ZoomSlider.IsKeyboardFocusWithin)
        {
            TryExecute(vm.NextImageCommand);
            return true;
        }

        if (e.Key == Key.Delete)
        {
            if (this.ImageList.IsKeyboardFocusWithin)
            {
                return TryExecute(vm.RemoveSelectedImageCommand);
            }

            return TryExecute(vm.DeleteSelectedAnnotationCommand);
        }

        return false;
    }

    private static bool TryExecute(ICommand command)
    {
        if (!command.CanExecute(null))
        {
            return false;
        }

        command.Execute(null);
        return true;
    }

    private void OnImageListContextMenuOpening(object? sender, EventArgs e)
    {
        if (this.DataContext is not MainViewModel vm || this.removeImageMenuItem is null)
        {
            return;
        }

        this.removeImageMenuItem.IsEnabled = vm.RemoveSelectedImageCommand.CanExecute(null);
    }

    private void OnImageListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this.ImageList).Properties.IsRightButtonPressed)
        {
            return;
        }

        if (this.DataContext is not MainViewModel vm)
        {
            return;
        }

        if (e.Source is not Visual visual)
        {
            return;
        }

        var current = visual;
        while (current is not null && current is not ListBoxItem && current != this.ImageList)
        {
            current = current.GetVisualParent();
        }

        if (current is not ListBoxItem { DataContext: ImageRowViewModel row })
        {
            return;
        }

        vm.SelectedRow = row;
    }

    private void OnHorizontalScrollChanged(double value)
    {
        if (this.syncingView)
        {
            return;
        }

        this.Canvas.HorizontalOffset = value;
    }

    private void OnVerticalScrollChanged(double value)
    {
        if (this.syncingView)
        {
            return;
        }

        this.Canvas.VerticalOffset = value;
    }

    private void OnZoomSliderChanged(double value)
    {
        if (this.syncingView)
        {
            return;
        }

        this.Canvas.SetZoom(SliderToZoom(value));
    }

    private void SyncViewControls()
    {
        this.syncingView = true;
        try
        {
            this.ApplyScrollBar(
                this.HorizontalScroll,
                this.Canvas.HorizontalOffset,
                this.Canvas.HorizontalExtent,
                this.Canvas.HorizontalViewport);
            this.ApplyScrollBar(
                this.VerticalScroll,
                this.Canvas.VerticalOffset,
                this.Canvas.VerticalExtent,
                this.Canvas.VerticalViewport);
            var sliderZoom = SliderToZoom(this.ZoomSlider.Value);
            if (Math.Abs(sliderZoom - this.Canvas.Zoom) > 0.001)
            {
                this.ZoomSlider.Value = ZoomToSlider(this.Canvas.Zoom);
            }

            this.ZoomLabel.Text = this.Canvas.Zoom.ToString("0.##", CultureInfo.InvariantCulture) + "×";
        }
        finally
        {
            this.syncingView = false;
        }
    }

    private void ApplyScrollBar(ScrollBar bar, double offset, double extent, double viewport)
    {
        var maximum = Math.Max(0, extent - viewport);
        bar.Maximum = maximum;
        bar.ViewportSize = viewport;
        bar.SmallChange = 16;
        bar.LargeChange = Math.Max(16, viewport * 0.9);
        bar.Value = Math.Clamp(offset, 0, maximum);
        bar.IsEnabled = maximum > 0.5;
    }

    private static double SliderToZoom(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return AnnotationCanvas.MinZoom * Math.Pow(AnnotationCanvas.MaxZoom / AnnotationCanvas.MinZoom, t);
    }

    private static double ZoomToSlider(double zoom)
    {
        zoom = Math.Clamp(zoom, AnnotationCanvas.MinZoom, AnnotationCanvas.MaxZoom);
        return Math.Log(zoom / AnnotationCanvas.MinZoom) / Math.Log(AnnotationCanvas.MaxZoom / AnnotationCanvas.MinZoom);
    }
}
