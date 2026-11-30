// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using System.Globalization;

using Annotator.NET.Services;
using Annotator.NET.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

public partial class MainWindow : Window
{
    private bool syncingView;
    private MenuItem? removeImageMenuItem;

    public MainWindow()
    {
        this.InitializeComponent();
        this.Title = AppBranding.DisplayName;
        this.Loaded += this.OnLoaded;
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

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (this.DataContext is not MainViewModel vm)
        {
            return;
        }

        if (vm.HasCurrentImage && vm.CanSwitchImage)
        {
            if (e.Key == Key.V)
            {
                vm.CurrentTool = EditorTool.Select;
            }

            if (e.Key == Key.B)
            {
                vm.CurrentTool = EditorTool.Box;
            }

            if (e.Key == Key.P)
            {
                vm.CurrentTool = EditorTool.Polygon;
            }
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Source is not TextBox)
        {
            if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                if (vm.RedoCommand.CanExecute(null))
                {
                    vm.RedoCommand.Execute(null);
                }

                e.Handled = true;
                return;
            }

            if (e.Key == Key.Z)
            {
                if (vm.UndoCommand.CanExecute(null))
                {
                    vm.UndoCommand.Execute(null);
                }

                e.Handled = true;
                return;
            }

            if (e.Key == Key.Y)
            {
                if (vm.RedoCommand.CanExecute(null))
                {
                    vm.RedoCommand.Execute(null);
                }

                e.Handled = true;
                return;
            }
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.S)
        {
            _ = vm.SaveProjectCommand.ExecuteAsync(null);
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Source is not TextBox)
        {
            if (e.Key is Key.OemPlus or Key.Add)
            {
                this.Canvas.ZoomIn();
                e.Handled = true;
            }
            else if (e.Key is Key.OemMinus or Key.Subtract)
            {
                this.Canvas.ZoomOut();
                e.Handled = true;
            }
            else if (e.Key is Key.D0 or Key.NumPad0)
            {
                this.Canvas.ResetZoom();
                e.Handled = true;
            }
        }

        if (e.Key == Key.F1)
        {
            vm.ShowManualCommand.Execute(null);
        }

        if (e.Key == Key.Left)
        {
            vm.PreviousImageCommand.Execute(null);
        }

        if (e.Key == Key.Right)
        {
            vm.NextImageCommand.Execute(null);
        }

        if (e.Key == Key.Delete && e.Source is not TextBox)
        {
            if (this.ImageList.IsKeyboardFocusWithin)
            {
                if (vm.RemoveSelectedImageCommand.CanExecute(null))
                {
                    _ = vm.RemoveSelectedImageCommand.ExecuteAsync(null);
                }

                e.Handled = true;
            }
            else if (vm.DeleteSelectedAnnotationCommand.CanExecute(null))
            {
                _ = vm.DeleteSelectedAnnotationCommand.ExecuteAsync(null);
                e.Handled = true;
            }
        }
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
