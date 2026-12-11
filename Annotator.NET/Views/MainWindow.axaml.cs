// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using System.Globalization;
using System.Windows.Input;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Annotator.NET.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

public partial class MainWindow : Window
{
    private readonly Func<bool> allowImageSwitch;
    private bool syncingView;
    private bool allowClose;
    private bool handlingClose;
    private bool isLoaded;
    private bool isClosed;
    private MainViewModel? subscribedVm;
    private MenuItem? removeImageMenuItem;
    private ContextMenu? imageListContextMenu;
    private FileDialogService? attachedDialogs;
    private UserInteractionService? attachedUi;

    public MainWindow()
    {
        this.InitializeComponent();
        this.allowImageSwitch = this.CanSwitchImage;
        this.Title = AppBranding.DisplayName;
        this.Loaded += this.OnLoaded;
        this.Closed += this.OnClosed;
        this.Closing += this.OnClosing;
        this.KeyDown += this.OnKeyDown;
        this.Canvas.ViewTransformChanged += this.OnCanvasViewTransformChanged;
        this.Canvas.OpenPolygonChanged += this.OnCanvasOpenPolygonChanged;
        this.Canvas.AnnotationCreated += this.OnCanvasAnnotationCreated;
        this.Canvas.SelectionChanged += this.OnCanvasSelectionChanged;
        this.Canvas.AnnotationClassChanged += this.OnCanvasAnnotationClassChanged;
        this.Canvas.AnnotationEditBeginning += this.OnCanvasAnnotationEditBeginning;
        this.Canvas.AnnotationEdited += this.OnCanvasAnnotationEdited;
        this.Canvas.AnnotationEditCancelled += this.OnCanvasAnnotationEditCancelled;
        this.HorizontalScroll.ValueChanged += this.OnHorizontalScrollValueChanged;
        this.VerticalScroll.ValueChanged += this.OnVerticalScrollValueChanged;
        this.ZoomSlider.ValueChanged += this.OnZoomSliderValueChanged;
        this.ImageList.PointerPressed += this.OnImageListPointerPressed;
        this.removeImageMenuItem = new MenuItem { Header = "Remove image..." };
        this.imageListContextMenu = new ContextMenu
        {
            Items = { this.removeImageMenuItem },
        };
        this.imageListContextMenu.Opening += this.OnImageListContextMenuOpening;
        this.ImageList.ContextMenu = this.imageListContextMenu;
        this.SyncViewControls();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.isLoaded && !this.isClosed)
        {
            this.SyncViewModelAttachment();
        }
    }

    private void OnLoaded(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (this.isClosed)
        {
            return;
        }

        this.isLoaded = true;
        this.SyncViewModelAttachment();
    }

    private void SyncViewModelAttachment()
    {
        if (this.DataContext is MainViewModel vm)
        {
            this.AttachViewModel(vm);
        }
        else
        {
            this.DetachViewModel();
        }
    }

    private void AttachViewModel(MainViewModel vm)
    {
        if (ReferenceEquals(this.subscribedVm, vm))
        {
            return;
        }

        this.DetachViewModel();

        this.subscribedVm = vm;
        vm.CloseRequested += this.OnViewModelCloseRequested;
        vm.ShowManualRequested += this.OnViewModelShowManualRequested;
        vm.EditClassesRequested += this.OnViewModelEditClassesRequested;
        vm.AllowImageSwitch = this.allowImageSwitch;

        var dialogs = new FileDialogService(this);
        var ui = new UserInteractionService(this);
        this.attachedDialogs = dialogs;
        this.attachedUi = ui;
        vm.AttachServices(dialogs, ui);

        if (this.removeImageMenuItem is not null)
        {
            this.removeImageMenuItem.Command = vm.RemoveSelectedImageCommand;
        }
    }

    private void DetachViewModel()
    {
        var vm = this.subscribedVm;
        if (vm is not null)
        {
            vm.CloseRequested -= this.OnViewModelCloseRequested;
            vm.ShowManualRequested -= this.OnViewModelShowManualRequested;
            vm.EditClassesRequested -= this.OnViewModelEditClassesRequested;
            if (ReferenceEquals(vm.AllowImageSwitch, this.allowImageSwitch))
            {
                vm.AllowImageSwitch = null;
            }

            vm.DetachServices(this.attachedDialogs, this.attachedUi);
            this.subscribedVm = null;
        }

        this.attachedDialogs = null;
        this.attachedUi = null;
        if (this.removeImageMenuItem is not null)
        {
            this.removeImageMenuItem.Command = null;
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
            vm.RequestCloseWhileBusy();
            return;
        }

        if (this.Canvas.HasActiveDrag)
        {
            this.Canvas.CancelActiveDrag();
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
        this.isLoaded = false;
        this.isClosed = true;
        this.DetachViewModel();

        this.Loaded -= this.OnLoaded;
        this.Closed -= this.OnClosed;
        this.Closing -= this.OnClosing;
        this.KeyDown -= this.OnKeyDown;
        this.Canvas.ViewTransformChanged -= this.OnCanvasViewTransformChanged;
        this.Canvas.OpenPolygonChanged -= this.OnCanvasOpenPolygonChanged;
        this.Canvas.AnnotationCreated -= this.OnCanvasAnnotationCreated;
        this.Canvas.SelectionChanged -= this.OnCanvasSelectionChanged;
        this.Canvas.AnnotationClassChanged -= this.OnCanvasAnnotationClassChanged;
        this.Canvas.AnnotationEditBeginning -= this.OnCanvasAnnotationEditBeginning;
        this.Canvas.AnnotationEdited -= this.OnCanvasAnnotationEdited;
        this.Canvas.AnnotationEditCancelled -= this.OnCanvasAnnotationEditCancelled;
        this.HorizontalScroll.ValueChanged -= this.OnHorizontalScrollValueChanged;
        this.VerticalScroll.ValueChanged -= this.OnVerticalScrollValueChanged;
        this.ZoomSlider.ValueChanged -= this.OnZoomSliderValueChanged;
        this.ImageList.PointerPressed -= this.OnImageListPointerPressed;
        if (this.imageListContextMenu is not null)
        {
            this.imageListContextMenu.Opening -= this.OnImageListContextMenuOpening;
            this.imageListContextMenu = null;
        }
    }

    private bool CanSwitchImage() => !this.Canvas.HasOpenPolygon && !this.Canvas.HasActiveDrag;

    private void OnViewModelCloseRequested(object? sender, EventArgs e)
    {
        this.Close();
    }

    private async void OnViewModelShowManualRequested(object? sender, EventArgs e)
    {
        if (this.isClosed)
        {
            return;
        }

        var dialog = new HelpWindow(ManualContent.Load())
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        await dialog.ShowDialog(this);
    }

    private async void OnViewModelEditClassesRequested(object? sender, EventArgs e)
    {
        if (this.isClosed || this.DataContext is not MainViewModel vm)
        {
            return;
        }

        var dialog = new ClassEditorWindow(vm.Classes.ToList(), vm.AnnotationClassIds())
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        await dialog.ShowDialog(this);
        if (!this.isClosed
            && ReferenceEquals(this.subscribedVm, vm)
            && dialog.AcceptedClasses is { } classes)
        {
            vm.ApplyEditedClasses(classes);
        }
    }

    private void OnCanvasViewTransformChanged(object? sender, EventArgs e) => this.SyncViewControls();

    private void OnCanvasOpenPolygonChanged(object? sender, EventArgs e)
    {
        if (this.DataContext is MainViewModel vm)
        {
            vm.RefreshImageSwitchLock();
        }
    }

    private void OnCanvasAnnotationCreated(object? sender, Annotation ann)
    {
        if (this.DataContext is MainViewModel vm)
        {
            vm.CommitAnnotation(ann);
        }
    }

    private void OnCanvasSelectionChanged(object? sender, Annotation? ann)
    {
        if (this.DataContext is MainViewModel vm)
        {
            vm.SelectAnnotation(ann);
        }
    }

    private void OnCanvasAnnotationClassChanged(object? sender, AnnotationClassChangedEventArgs e)
    {
        if (this.DataContext is MainViewModel vm)
        {
            vm.ChangeAnnotationClass(e.Annotation, e.NewClassId);
            this.Canvas.InvalidateVisual();
        }
    }

    private void OnCanvasAnnotationEditBeginning(object? sender, EventArgs e)
    {
        if (this.DataContext is MainViewModel vm)
        {
            vm.BeginAnnotationEdit();
        }
    }

    private void OnCanvasAnnotationEdited(object? sender, Annotation e)
    {
        if (this.DataContext is MainViewModel vm)
        {
            vm.CommitAnnotationEdit();
        }
    }

    private void OnCanvasAnnotationEditCancelled(object? sender, EventArgs e)
    {
        if (this.DataContext is MainViewModel vm)
        {
            vm.CancelAnnotationEdit();
        }
    }

    private void OnHorizontalScrollValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
        => this.OnHorizontalScrollChanged(e.NewValue);

    private void OnVerticalScrollValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
        => this.OnVerticalScrollChanged(e.NewValue);

    private void OnZoomSliderValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
        => this.OnZoomSliderChanged(e.NewValue);

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (this.DataContext is not MainViewModel vm || vm.IsBusy)
        {
            return;
        }

        if (this.TryHandleToolShortcut(vm, e)
            || this.TryHandleControlShortcut(vm, e)
            || this.TryHandleNavigationShortcut(vm, e)
            || this.TryForwardCanvasEditorKey(e))
        {
            e.Handled = true;
        }
    }

    private bool TryForwardCanvasEditorKey(KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None
            || e.Source is TextBox
            || this.Canvas.IsKeyboardFocusWithin
            || e.Key is not (Key.Enter or Key.Back or Key.Escape))
        {
            return false;
        }

        return this.Canvas.TryHandleEditorKey(e);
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

        if (e.Key == Key.OemPlus && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            this.Canvas.ZoomIn();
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
