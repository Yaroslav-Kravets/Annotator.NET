// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using System.Collections.Specialized;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Annotator.NET.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

public class AnnotationCanvas : Control
{
    private const double HandleHitRadius = 8;
    private const double MinBoxSize = 0.005;
    private const double HandleDrawRadius = 5;
    private const double CloseSnapRadiusPixels = 14;
    private const double CloseSnapFirstHandleRadius = 8;
    public const double MinZoom = 0.25;
    public const double MaxZoom = 32;
    public const double FitZoom = 1;
    private const double ZoomStep = 1.1;
    private static readonly IBrush CloseSnapHighlightFill = new SolidColorBrush(Color.Parse("#E6A817"));
    public static readonly StyledProperty<Bitmap?> ImageProperty =
        AvaloniaProperty.Register<AnnotationCanvas, Bitmap?>(nameof(Image));

    public static readonly StyledProperty<IList<Annotation>?> AnnotationsProperty =
        AvaloniaProperty.Register<AnnotationCanvas, IList<Annotation>?>(nameof(Annotations));

    public static readonly StyledProperty<EditorTool> ToolProperty =
        AvaloniaProperty.Register<AnnotationCanvas, EditorTool>(nameof(Tool), EditorTool.Box);

    public static readonly StyledProperty<int> ClassIdProperty =
        AvaloniaProperty.Register<AnnotationCanvas, int>(nameof(ClassId));

    public static readonly StyledProperty<IList<LabelClass>?> LabelClassesProperty =
        AvaloniaProperty.Register<AnnotationCanvas, IList<LabelClass>?>(nameof(LabelClasses));

    public static readonly StyledProperty<Annotation?> SelectedAnnotationProperty =
        AvaloniaProperty.Register<AnnotationCanvas, Annotation?>(
            nameof(SelectedAnnotation),
            defaultBindingMode: BindingMode.TwoWay);

    public event EventHandler<Annotation>? AnnotationCreated;

    public event EventHandler<Annotation?>? SelectionChanged;

    public event EventHandler<AnnotationClassChangedEventArgs>? AnnotationClassChanged;

    public event EventHandler? ViewTransformChanged;

    public event EventHandler? AnnotationEditBeginning;

    public event EventHandler<Annotation>? AnnotationEdited;

    public event EventHandler? AnnotationEditCancelled;

    public event EventHandler? OpenPolygonChanged;

    private readonly List<Point> polygonDraft = new();
    private bool openPolygonNotified;
    private Rect imageRect;
    private Point? dragStart;
    private Point? dragCurrent;
    private Point? polygonCursor;
    private Annotation? moving;
    private Point moveStart;
    private NormalizedBox? moveStartBox;
    private List<double>? moveStartPolygon;
    private int editHandleIndex = -1;
    private Annotation? editTarget;
    private NormalizedBox? editStartBox;
    private List<double>? editStartPolygon;
    private bool polygonSuppressPressUntilRelease;
    private Annotation? pendingClassMenuAnnotation;
    private bool geometryEditPending;
    private DispatcherTimer? marchingAnts;
    private bool marchingAntsRunning;
    private double marchingAntOffset;
    private double zoom = FitZoom;
    private double panX;
    private double panY;
    private bool panning;
    private Point? panDragOrigin;
    private double panDragStartX;
    private double panDragStartY;
    private IPointer? capturedPanPointer;
    private IPointer? capturedDragPointer;
    private INotifyCollectionChanged? watchedClasses;
    private INotifyCollectionChanged? watchedAnnotations;
    private bool isAttachedToVisualTree;
    private ContextMenu? activeClassMenu;

    public Bitmap? Image
    {
        get => this.GetValue(ImageProperty);
        set => this.SetValue(ImageProperty, value);
    }

    public IList<Annotation>? Annotations
    {
        get => this.GetValue(AnnotationsProperty);
        set => this.SetValue(AnnotationsProperty, value);
    }

    public EditorTool Tool
    {
        get => this.GetValue(ToolProperty);
        set => this.SetValue(ToolProperty, value);
    }

    public int ClassId
    {
        get => this.GetValue(ClassIdProperty);
        set => this.SetValue(ClassIdProperty, value);
    }

    public IList<LabelClass>? LabelClasses
    {
        get => this.GetValue(LabelClassesProperty);
        set => this.SetValue(LabelClassesProperty, value);
    }

    public Annotation? SelectedAnnotation
    {
        get => this.GetValue(SelectedAnnotationProperty);
        set => this.SetValue(SelectedAnnotationProperty, value);
    }

    static AnnotationCanvas()
    {
        AnnotationsProperty.Changed.AddClassHandler<AnnotationCanvas>((c, e) =>
        {
            c.CloseActiveClassMenu();
            c.WatchCollection(ref c.watchedAnnotations, e.NewValue);
        });
        ImageProperty.Changed.AddClassHandler<AnnotationCanvas>((c, _) =>
        {
            c.CloseActiveClassMenu();
            c.CancelPan();
            c.CancelActiveDrag();
            c.zoom = FitZoom;
            c.panX = 0;
            c.panY = 0;
            c.InvalidateVisual();
            c.ViewTransformChanged?.Invoke(c, EventArgs.Empty);
        });
        AffectsRender<AnnotationCanvas>(ToolProperty, ClassIdProperty, SelectedAnnotationProperty, LabelClassesProperty);
        LabelClassesProperty.Changed.AddClassHandler<AnnotationCanvas>((c, e) =>
        {
            c.CloseActiveClassMenu();
            c.WatchCollection(ref c.watchedClasses, e.NewValue);
        });
        ToolProperty.Changed.AddClassHandler<AnnotationCanvas>((c, e) =>
        {
            c.CloseActiveClassMenu();
            c.CancelActiveDrag();
            if (e.NewValue is not EditorTool.Polygon)
            {
                c.polygonCursor = null;
            }

            c.UpdateMarchingAnts();
        });
    }

    public double Zoom => this.zoom;

    public bool HasOpenPolygon => this.polygonDraft.Count > 0;

    public bool HasActiveDrag =>
        this.dragStart is not null
        || this.dragCurrent is not null
        || this.moving is not null
        || this.editTarget is not null
        || this.geometryEditPending;

    internal bool IsMarchingAntsRunning => this.marchingAntsRunning;

    internal Point? PolygonCursor => this.polygonCursor;

    internal bool IsPanPointerCaptured =>
        this.capturedPanPointer is { } panPointer && panPointer.Captured == this;

    internal bool IsDragPointerCaptured =>
        this.capturedDragPointer is { } dragPointer && dragPointer.Captured == this;

    internal ContextMenu? ActiveClassMenu => this.activeClassMenu;

    internal event EventHandler? VisualInvalidated;

    public double HorizontalExtent => this.MeasuredExtent(horizontal: true);

    public double VerticalExtent => this.MeasuredExtent(horizontal: false);

    public double HorizontalViewport => Math.Max(0, this.Bounds.Width);

    public double VerticalViewport => Math.Max(0, this.Bounds.Height);

    public double HorizontalOffset
    {
        get => ScrollFromPan(this.panX, this.Bounds.Width, this.HorizontalExtent);
        set => this.SetOffset(horizontal: true, value);
    }

    public double VerticalOffset
    {
        get => ScrollFromPan(this.panY, this.Bounds.Height, this.VerticalExtent);
        set => this.SetOffset(horizontal: false, value);
    }

    public void ZoomIn() => this.ZoomBy(ZoomStep, this.ZoomAnchor());

    public void ZoomOut() => this.ZoomBy(1 / ZoomStep, this.ZoomAnchor());

    public void SetZoom(double value)
    {
        var next = Math.Clamp(value, MinZoom, MaxZoom);
        if (!this.TryEnsureImageRect())
        {
            if (Math.Abs(this.zoom - next) < 1e-6)
            {
                return;
            }

            this.zoom = next;
            this.InvalidateVisual();
            this.ViewTransformChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        this.ZoomBy(next / this.zoom, new Point(this.Bounds.Width / 2, this.Bounds.Height / 2));
    }

    public void ResetZoom()
    {
        this.CancelPan();
        if (Math.Abs(this.zoom - FitZoom) < 1e-6 && Math.Abs(this.panX) < 1e-6 && Math.Abs(this.panY) < 1e-6)
        {
            return;
        }

        var hadRect = this.TryEnsureImageRect();
        var old = this.imageRect;
        this.zoom = FitZoom;
        this.panX = 0;
        this.panY = 0;
        if (!hadRect)
        {
            this.InvalidateVisual();
            this.ViewTransformChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        this.ApplyViewChange(old);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        this.isAttachedToVisualTree = true;
        this.Focusable = true;
        this.ClipToBounds = true;
        this.WatchCollection(ref this.watchedClasses, this.LabelClasses);
        this.WatchCollection(ref this.watchedAnnotations, this.Annotations);
        this.UpdateMarchingAnts();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        this.isAttachedToVisualTree = false;
        this.CloseActiveClassMenu();
        this.CancelPan();
        this.CancelActiveDrag();
        this.StopAndReleaseMarchingAnts();
        this.WatchCollection(ref this.watchedClasses, null);
        this.WatchCollection(ref this.watchedAnnotations, null);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var old = this.imageRect;
        if (!this.HasRenderableImage())
        {
            this.panX = 0;
            this.panY = 0;
            this.ViewTransformChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        this.ClampPan();
        this.ApplyViewChange(old);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        this.Focus();
        var p = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsMiddleButtonPressed)
        {
            if (!this.HasActiveDrag
                && !this.panning
                && !this.polygonSuppressPressUntilRelease
                && this.TryEnsureImageRect()
                && this.HasScrollableOverflow())
            {
                this.BeginPan(e.Pointer, p);
                e.Handled = true;
            }

            return;
        }

        if (this.panning)
        {
            e.Handled = true;
            return;
        }

        if (!this.TryEnsureImageRect() || !this.AcceptsPointer(p))
        {
            return;
        }

        if (props.IsRightButtonPressed)
        {
            if (this.HasOpenPolygon || this.HasActiveDrag || this.polygonSuppressPressUntilRelease)
            {
                return;
            }

            var hit = this.HitTest(p);
            if (hit is null)
            {
                return;
            }

            this.SelectedAnnotation = hit;
            this.SelectionChanged?.Invoke(this, hit);
            this.ShowChangeClassMenu(hit);
            e.Handled = true;
            return;
        }

        if (!props.IsLeftButtonPressed)
        {
            return;
        }

        if (this.Tool == EditorTool.Select)
        {
            this.editTarget = null;
            this.editHandleIndex = -1;
            this.editStartBox = null;
            this.editStartPolygon = null;
            this.moving = null;
            this.moveStartPolygon = null;
            this.moveStartBox = null;

            if (this.TryHitSelectedHandle(p, out var handleAnn, out var handleIndex) && handleAnn is not null)
            {
                this.editTarget = handleAnn;
                this.editHandleIndex = handleIndex;
                if (handleAnn.Kind == AnnotationKind.Box && handleAnn.Box is not null)
                {
                    this.editStartBox = new NormalizedBox
                    {
                        X = handleAnn.Box.X,
                        Y = handleAnn.Box.Y,
                        Width = handleAnn.Box.Width,
                        Height = handleAnn.Box.Height,
                    };
                }
                else if (handleAnn.Kind == AnnotationKind.Polygon)
                {
                    this.editStartPolygon = handleAnn.PolygonPoints.ToList();
                }
            }
            else
            {
                var hit = this.HitTest(p);
                this.SelectedAnnotation = hit;
                this.SelectionChanged?.Invoke(this, hit);
                if (hit?.Kind == AnnotationKind.Box && hit.Box is not null)
                {
                    this.moving = hit;
                    this.moveStart = p;
                    this.moveStartBox = new NormalizedBox
                    {
                        X = hit.Box.X,
                        Y = hit.Box.Y,
                        Width = hit.Box.Width,
                        Height = hit.Box.Height,
                    };
                }
                else if (hit?.Kind == AnnotationKind.Polygon && hit.PolygonPoints.Count >= 6)
                {
                    this.moving = hit;
                    this.moveStart = p;
                    this.moveStartPolygon = hit.PolygonPoints.ToList();
                }
            }

            if (this.moving is not null || this.editTarget is not null)
            {
                this.ArmGeometryEdit();
                this.CaptureDragPointer(e.Pointer);
            }

            this.InvalidateVisual();
            return;
        }

        if (this.Tool == EditorTool.Box)
        {
            this.dragStart = p;
            this.dragCurrent = p;
            this.CaptureDragPointer(e.Pointer);
            this.UpdateMarchingAnts();
            return;
        }

        if (this.Tool == EditorTool.Polygon)
        {
            if (this.polygonSuppressPressUntilRelease)
            {
                return;
            }

            if (e.ClickCount >= 2)
            {
                if (this.polygonDraft.Count >= 3)
                {
                    this.FinishPolygonFromPointer(e.Pointer);
                }

                return;
            }

            if (this.IsPolygonCloseSnap(p))
            {
                this.FinishPolygonFromPointer(e.Pointer);
                return;
            }

            this.polygonDraft.Add(p);
            this.UpdateMarchingAnts();
            this.NotifyOpenPolygonChanged();
            this.InvalidateVisual();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (this.panning && this.panDragOrigin is { } origin)
        {
            var old = this.imageRect;
            this.panX = this.panDragStartX + (p.X - origin.X);
            this.panY = this.panDragStartY + (p.Y - origin.Y);
            this.ClampPan();
            if (this.HasRenderableImage())
            {
                this.ApplyViewChange(old);
            }

            e.Handled = true;
            return;
        }

        if (this.Tool == EditorTool.Box && this.dragStart is not null)
        {
            this.dragCurrent = p;
            this.InvalidateVisual();
            return;
        }

        if (this.Tool == EditorTool.Select && this.editTarget is not null && this.editHandleIndex >= 0)
        {
            var norm = this.ToNormalized(p);
            if (this.editTarget.Kind == AnnotationKind.Box && this.editTarget.Box is not null && this.editStartBox is not null)
            {
                ApplyBoxCornerDrag(this.editTarget.Box, this.editStartBox, this.editHandleIndex, norm);
            }
            else if (this.editTarget.Kind == AnnotationKind.Polygon)
            {
                ApplyPolygonVertexDrag(this.editTarget.PolygonPoints, this.editHandleIndex, norm);
            }

            this.InvalidateVisual();
            return;
        }

        if (this.Tool == EditorTool.Select && this.moving is not null)
        {
            var startNorm = this.ToNormalized(this.moveStart);
            var curNorm = this.ToNormalized(p);
            var dx = curNorm.X - startNorm.X;
            var dy = curNorm.Y - startNorm.Y;

            if (this.moving.Kind == AnnotationKind.Box && this.moveStartBox is not null && this.moving.Box is not null)
            {
                this.moving.Box.X = Math.Clamp(this.moveStartBox.X + dx, 0, Math.Max(0, 1 - this.moveStartBox.Width));
                this.moving.Box.Y = Math.Clamp(this.moveStartBox.Y + dy, 0, Math.Max(0, 1 - this.moveStartBox.Height));
                this.moving.Box.Width = this.moveStartBox.Width;
                this.moving.Box.Height = this.moveStartBox.Height;
            }
            else if (this.moving.Kind == AnnotationKind.Polygon && this.moveStartPolygon is not null)
            {
                var (cdx, cdy) = ClampPolygonMoveDelta(this.moveStartPolygon, dx, dy);
                for (var i = 0; i < this.moveStartPolygon.Count; i += 2)
                {
                    this.moving.PolygonPoints[i] = this.moveStartPolygon[i] + cdx;
                    this.moving.PolygonPoints[i + 1] = this.moveStartPolygon[i + 1] + cdy;
                }
            }

            this.InvalidateVisual();
            return;
        }

        if (this.Tool == EditorTool.Polygon && this.TryEnsureImageRect())
        {
            this.polygonCursor = this.imageRect.Contains(p) || this.IsPolygonCloseSnap(p) ? p : null;
            this.InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (this.panning && e.InitialPressMouseButton == MouseButton.Middle)
        {
            this.CancelPan();
            return;
        }

        if (e.InitialPressMouseButton != MouseButton.Left)
        {
            return;
        }

        var pendingClassMenu = this.pendingClassMenuAnnotation;
        this.ResetPolygonPointerCloseState();
        Annotation? createdAnnotation = null;
        Annotation? editedAnnotation = null;
        var editCancelled = false;

        if (this.Tool == EditorTool.Box && this.dragStart is not null && this.dragCurrent is not null)
        {
            var a = this.ToNormalized(this.dragStart.Value);
            var b = this.ToNormalized(this.dragCurrent.Value);
            var x = Math.Min(a.X, b.X);
            var y = Math.Min(a.Y, b.Y);
            var w = Math.Abs(a.X - b.X);
            var h = Math.Abs(a.Y - b.Y);
            if (w > MinBoxSize && h > MinBoxSize)
            {
                createdAnnotation = new Annotation
                {
                    ClassId = this.ClassId,
                    Kind = AnnotationKind.Box,
                    Box = new NormalizedBox { X = x, Y = y, Width = w, Height = h },
                };
            }
        }
        else
        {
            (editedAnnotation, editCancelled) = this.CompleteGeometryEdit();
        }

        this.ClearDragState();
        this.ReleaseDragPointer(e.Pointer);
        this.UpdateMarchingAnts();
        this.InvalidateVisual();

        if (createdAnnotation is not null)
        {
            this.PublishNewAnnotation(createdAnnotation);
        }
        else if (pendingClassMenu is not null
                 && this.isAttachedToVisualTree
                 && ReferenceEquals(this.SelectedAnnotation, pendingClassMenu))
        {
            this.ShowChangeClassMenu(pendingClassMenu);
        }
        else if (editedAnnotation is not null)
        {
            this.AnnotationEdited?.Invoke(this, editedAnnotation);
        }
        else if (editCancelled)
        {
            this.AnnotationEditCancelled?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        this.CancelPan();
        this.CancelActiveDrag(releaseCapture: false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        this.TryHandleEditorKey(e);
    }

    internal bool TryHandleEditorKey(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && this.Tool == EditorTool.Polygon && this.polygonDraft.Count >= 3)
        {
            this.FinishPolygon();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.Back && this.Tool == EditorTool.Polygon && this.polygonDraft.Count > 0)
        {
            this.polygonDraft.RemoveAt(this.polygonDraft.Count - 1);
            this.UpdateMarchingAnts();
            this.NotifyOpenPolygonChanged();
            this.InvalidateVisual();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.Escape)
        {
            var hadDraft = this.polygonDraft.Count > 0 || this.polygonCursor is not null;
            var hadDrag = this.HasActiveDrag;
            this.polygonDraft.Clear();
            this.polygonCursor = null;
            this.CancelActiveDrag();
            this.UpdateMarchingAnts();
            this.NotifyOpenPolygonChanged();
            this.InvalidateVisual();
            if (hadDraft || hadDrag)
            {
                e.Handled = true;
                return true;
            }
        }

        return false;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var delta = e.Delta.Y;
        if (Math.Abs(delta) < 0.01 || !this.TryEnsureImageRect())
        {
            return;
        }

        if (Math.Abs(delta) >= 20)
        {
            delta /= 120;
        }

        this.ZoomBy(Math.Pow(ZoomStep, delta), e.GetPosition(this));
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        using (context.PushClip(new Rect(this.Bounds.Size)))
        {
            context.FillRectangle(Brushes.Black, new Rect(this.Bounds.Size));
            if (!this.TryEnsureImageRect())
            {
                return;
            }

            context.DrawImage(this.Image!, new Rect(this.Image!.Size), this.imageRect);

            if (this.Annotations is not null)
            {
                foreach (var ann in this.Annotations)
                {
                    this.DrawAnnotation(context, ann, ann == this.SelectedAnnotation);
                }
            }

            if (this.Tool == EditorTool.Box && this.dragStart is not null && this.dragCurrent is not null)
            {
                this.DrawDraftBox(context, this.dragStart.Value, this.dragCurrent.Value);
            }

            if (this.Tool == EditorTool.Polygon && (this.polygonDraft.Count > 0 || this.polygonCursor is not null))
            {
                this.DrawDraftPolygon(context);
            }
        }
    }

    private void DrawAnnotation(DrawingContext ctx, Annotation ann, bool selected)
    {
        var color = this.BrushForClass(ann.ClassId);
        var pen = new Pen(color, 1);
        if (ann.Kind == AnnotationKind.Box && ann.Box is not null)
        {
            var r = this.ToView(ann.Box);
            ctx.DrawRectangle(SemiTransparentFill(color), pen, r);
        }
        else if (ann.Kind == AnnotationKind.Polygon && ann.PolygonPoints.Count >= 4)
        {
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                var first = this.ToViewPoint(ann.PolygonPoints[0], ann.PolygonPoints[1]);
                gc.BeginFigure(first, true);
                for (var i = 2; i < ann.PolygonPoints.Count; i += 2)
                {
                    gc.LineTo(this.ToViewPoint(ann.PolygonPoints[i], ann.PolygonPoints[i + 1]));
                }

                gc.EndFigure(true);
            }

            ctx.DrawGeometry(SemiTransparentFill(color), pen, geo);
        }

        if (selected && this.Tool == EditorTool.Select)
        {
            this.DrawSelectionHandles(ctx, ann);
        }
    }

    private void DrawSelectionHandles(DrawingContext ctx, Annotation ann)
    {
        var outline = new Pen(Brushes.Black, 1);
        foreach (var pt in this.GetHandlePoints(ann))
        {
            ctx.DrawEllipse(Brushes.White, outline, pt, HandleDrawRadius, HandleDrawRadius);
        }
    }

    private void DrawDraftBox(DrawingContext ctx, Point a, Point b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        var w = Math.Abs(a.X - b.X);
        var h = Math.Abs(a.Y - b.Y);
        if (w < 2 || h < 2)
        {
            return;
        }

        var rect = new Rect(x, y, w, h);
        ctx.DrawRectangle(SemiTransparentFill(Brushes.White), null, rect);
        this.DrawContrastDashes(ctx, pen => ctx.DrawRectangle(null, pen, rect));

        var outline = new Pen(Brushes.Black, 1);
        foreach (var corner in new[] { new Point(x, y), new Point(x + w, y), new Point(x + w, y + h), new Point(x, y + h) })
        {
            ctx.DrawEllipse(Brushes.White, outline, corner, 4, 4);
        }
    }

    private void DrawDraftPolygon(DrawingContext ctx)
    {
        for (var i = 0; i < this.polygonDraft.Count - 1; i++)
        {
            var start = this.polygonDraft[i];
            var end = this.polygonDraft[i + 1];
            this.DrawContrastDashes(ctx, pen => ctx.DrawLine(pen, start, end));
        }

        var nearFirst = this.polygonCursor is { } hover &&
                        this.polygonDraft.Count >= 3 &&
                        IsWithinCloseSnap(hover, this.polygonDraft[0]);

        for (var i = 0; i < this.polygonDraft.Count; i++)
        {
            var pt = this.polygonDraft[i];
            if (i == 0 && nearFirst)
            {
                var outline = new Pen(Brushes.Black, 1);
                ctx.DrawEllipse(CloseSnapHighlightFill, outline, pt, CloseSnapFirstHandleRadius, CloseSnapFirstHandleRadius);
            }
            else
            {
                ctx.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 1), pt, 4, 4);
            }
        }

        if (this.polygonCursor is not { } cursor)
        {
            return;
        }

        if (this.polygonDraft.Count == 0)
        {
            ctx.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 1), cursor, 4, 4);
            return;
        }

        var last = this.polygonDraft[^1];
        this.DrawContrastDashes(ctx, pen => ctx.DrawLine(pen, last, cursor));

        if (nearFirst)
        {
            var first = this.polygonDraft[0];
            this.DrawContrastDashes(ctx, pen => ctx.DrawLine(pen, cursor, first));
        }
    }

    private void DrawContrastDashes(DrawingContext ctx, Action<Pen> draw)
    {
        var black = new Pen(Brushes.Black, 1, dashStyle: new DashStyle(new[] { 4.0, 4.0 }, this.marchingAntOffset));
        var white = new Pen(Brushes.White, 1, dashStyle: new DashStyle(new[] { 4.0, 4.0 }, this.marchingAntOffset + 4));
        draw(black);
        draw(white);
    }

    private bool IsPreviewActive =>
        (this.Tool == EditorTool.Box && this.dragStart is not null)
        || (this.Tool == EditorTool.Polygon && this.polygonDraft.Count > 0);

    private void UpdateMarchingAnts() => this.SyncMarchingAnts(this.isAttachedToVisualTree && this.IsPreviewActive);

    private void SyncMarchingAnts(bool active)
    {
        if (!active)
        {
            this.marchingAnts?.Stop();
            this.marchingAntsRunning = false;
            return;
        }

        if (this.marchingAntsRunning)
        {
            return;
        }

        if (this.marchingAnts is null)
        {
            this.marchingAnts = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            this.marchingAnts.Tick += this.OnMarchingAntsTick;
        }

        this.marchingAnts.Start();
        this.marchingAntsRunning = true;
    }

    private void StopAndReleaseMarchingAnts()
    {
        if (this.marchingAnts is not null)
        {
            this.marchingAnts.Stop();
            this.marchingAnts.Tick -= this.OnMarchingAntsTick;
            this.marchingAnts = null;
        }

        this.marchingAntsRunning = false;
    }

    private void OnMarchingAntsTick(object? sender, EventArgs e)
    {
        this.marchingAntOffset = (this.marchingAntOffset + 1) % 8;
        this.InvalidateVisual();
    }

    private bool AcceptsPointer(Point p)
    {
        if (this.imageRect.Contains(p))
        {
            return true;
        }

        if (this.Tool == EditorTool.Select && this.TryHitSelectedHandle(p, out _, out _))
        {
            return true;
        }

        return this.Tool == EditorTool.Polygon && this.IsPolygonCloseSnap(p);
    }

    private bool IsPolygonCloseSnap(Point p) =>
        this.polygonDraft.Count >= 3 && IsWithinCloseSnap(p, this.polygonDraft[0]);

    private static bool IsWithinCloseSnap(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt((dx * dx) + (dy * dy)) < CloseSnapRadiusPixels;
    }

    private void ShowChangeClassMenu(Annotation ann)
    {
        if (this.LabelClasses is null || this.LabelClasses.Count == 0)
        {
            return;
        }

        this.CloseActiveClassMenu();

        var menu = new ContextMenu();
        foreach (var cls in this.LabelClasses)
        {
            var classId = cls.Id;
            var item = new MenuItem
            {
                Header = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new Border
                        {
                            Width = 14,
                            Height = 14,
                            CornerRadius = new CornerRadius(2),
                            Background = BrushForHex(cls.ColorArgb),
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                        new TextBlock
                        {
                            Text = cls.Name,
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                    },
                },
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = classId == ann.ClassId,
            };
            item.Click += (_, _) =>
            {
                this.AnnotationClassChanged?.Invoke(this, new AnnotationClassChangedEventArgs(ann, classId));
            };
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(this.activeClassMenu, menu))
            {
                this.activeClassMenu = null;
            }
        };

        this.activeClassMenu = menu;
        menu.PlacementTarget = this;
        menu.Open(this);
    }

    private void CloseActiveClassMenu()
    {
        var menu = this.activeClassMenu;
        this.activeClassMenu = null;
        if (menu is not null && menu.IsOpen)
        {
            menu.Close();
        }
    }

    private void FinishPolygonFromPointer(IPointer pointer)
    {
        var created = this.FinishPolygon(showClassMenu: false);
        if (!this.isAttachedToVisualTree || this.Tool != EditorTool.Polygon)
        {
            this.ResetPolygonPointerCloseState();
            return;
        }

        this.pendingClassMenuAnnotation = created;
        this.polygonSuppressPressUntilRelease = true;
        this.CaptureDragPointer(pointer);
    }

    private Annotation? FinishPolygon(bool showClassMenu = true)
    {
        if (this.polygonDraft.Count < 3)
        {
            return null;
        }

        var pts = new List<double>();
        foreach (var p in this.polygonDraft)
        {
            var n = this.ToNormalized(p);
            pts.Add(n.X);
            pts.Add(n.Y);
        }

        this.polygonDraft.Clear();
        this.polygonCursor = null;
        this.UpdateMarchingAnts();
        this.NotifyOpenPolygonChanged();
        Annotation? created = null;
        if (YoloFormat.ComputePolygonArea(pts) >= YoloFormat.MinPolygonArea)
        {
            created = new Annotation { ClassId = this.ClassId, Kind = AnnotationKind.Polygon, PolygonPoints = pts };
            this.PublishNewAnnotation(created, showClassMenu);
        }

        this.InvalidateVisual();
        return created;
    }

    private void NotifyOpenPolygonChanged()
    {
        var open = this.polygonDraft.Count > 0;
        if (open == this.openPolygonNotified)
        {
            return;
        }

        this.openPolygonNotified = open;
        this.OpenPolygonChanged?.Invoke(this, EventArgs.Empty);
    }

    private void PublishNewAnnotation(Annotation ann, bool showClassMenu = true)
    {
        this.AnnotationCreated?.Invoke(this, ann);
        this.SelectedAnnotation = ann;
        this.SelectionChanged?.Invoke(this, ann);
        if (showClassMenu)
        {
            this.ShowChangeClassMenu(ann);
        }
    }

    private void ResetPolygonPointerCloseState()
    {
        this.polygonSuppressPressUntilRelease = false;
        this.pendingClassMenuAnnotation = null;
    }

    private bool TryHitSelectedHandle(Point p, out Annotation? ann, out int handleIndex)
    {
        ann = null;
        handleIndex = -1;
        if (this.Annotations is null || this.SelectedAnnotation is not { } selected || !this.Annotations.Contains(selected))
        {
            return false;
        }

        if (this.TryHitHandle(p, selected, out var idx))
        {
            ann = selected;
            handleIndex = idx;
            return true;
        }

        return false;
    }

    private bool TryHitHandle(Point p, Annotation ann, out int handleIndex)
    {
        handleIndex = -1;
        var handles = this.GetHandlePoints(ann);
        var bestDist = double.MaxValue;
        for (var i = 0; i < handles.Count; i++)
        {
            var dx = p.X - handles[i].X;
            var dy = p.Y - handles[i].Y;
            var dist = Math.Sqrt((dx * dx) + (dy * dy));
            if (dist < HandleHitRadius && dist < bestDist)
            {
                bestDist = dist;
                handleIndex = i;
            }
        }

        return handleIndex >= 0;
    }

    private List<Point> GetHandlePoints(Annotation ann)
    {
        var points = new List<Point>();
        if (ann.Kind == AnnotationKind.Box && ann.Box is not null)
        {
            var r = this.ToView(ann.Box);
            points.Add(new Point(r.X, r.Y));
            points.Add(new Point(r.Right, r.Y));
            points.Add(new Point(r.Right, r.Bottom));
            points.Add(new Point(r.X, r.Bottom));
        }
        else if (ann.Kind == AnnotationKind.Polygon)
        {
            for (var i = 0; i < ann.PolygonPoints.Count; i += 2)
            {
                points.Add(this.ToViewPoint(ann.PolygonPoints[i], ann.PolygonPoints[i + 1]));
            }
        }

        return points;
    }

    private void ArmGeometryEdit()
    {
        this.geometryEditPending = true;
        this.AnnotationEditBeginning?.Invoke(this, EventArgs.Empty);
    }

    public void CancelActiveDrag() => this.CancelActiveDrag(releaseCapture: true);

    private void CaptureDragPointer(IPointer pointer)
    {
        this.capturedDragPointer = pointer;
        pointer.Capture(this);
    }

    private void ReleaseDragPointer(IPointer? pointer)
    {
        var active = pointer ?? this.capturedDragPointer;
        this.capturedDragPointer = null;
        if (active is not null && active.Captured == this)
        {
            active.Capture(null);
        }
    }

    private void ClearDragState()
    {
        this.dragStart = null;
        this.dragCurrent = null;
        this.moving = null;
        this.moveStartBox = null;
        this.moveStartPolygon = null;
        this.editTarget = null;
        this.editHandleIndex = -1;
        this.editStartBox = null;
        this.editStartPolygon = null;
    }

    private void CancelActiveDrag(bool releaseCapture)
    {
        var wasActive = this.HasActiveDrag;
        if (this.moving is not null)
        {
            if (this.moving.Kind == AnnotationKind.Box && this.moving.Box is not null && this.moveStartBox is not null)
            {
                RestoreBox(this.moving.Box, this.moveStartBox);
            }
            else if (this.moving.Kind == AnnotationKind.Polygon && this.moveStartPolygon is not null)
            {
                RestorePolygon(this.moving.PolygonPoints, this.moveStartPolygon);
            }
        }

        if (this.editTarget is not null)
        {
            if (this.editTarget.Kind == AnnotationKind.Box && this.editTarget.Box is not null && this.editStartBox is not null)
            {
                RestoreBox(this.editTarget.Box, this.editStartBox);
            }
            else if (this.editTarget.Kind == AnnotationKind.Polygon && this.editStartPolygon is not null)
            {
                RestorePolygon(this.editTarget.PolygonPoints, this.editStartPolygon);
            }
        }

        var hadPendingEdit = this.geometryEditPending;
        this.geometryEditPending = false;
        this.ResetPolygonPointerCloseState();
        this.ClearDragState();

        if (releaseCapture)
        {
            this.ReleaseDragPointer(null);
        }
        else
        {
            this.capturedDragPointer = null;
        }

        if (wasActive)
        {
            this.UpdateMarchingAnts();
            this.InvalidateVisual();
        }

        if (hadPendingEdit)
        {
            this.AnnotationEditCancelled?.Invoke(this, EventArgs.Empty);
        }
    }

    private static void RestoreBox(NormalizedBox target, NormalizedBox source)
    {
        target.X = source.X;
        target.Y = source.Y;
        target.Width = source.Width;
        target.Height = source.Height;
    }

    private static void RestorePolygon(List<double> target, IReadOnlyList<double> source)
    {
        target.Clear();
        target.AddRange(source);
    }

    private (Annotation? Edited, bool Cancelled) CompleteGeometryEdit()
    {
        if (!this.geometryEditPending)
        {
            return (null, false);
        }

        if (this.Tool == EditorTool.Select && this.GeometryChanged())
        {
            if (this.ActivePolygonEditHasInsufficientArea())
            {
                this.RestoreActivePolygonEdit();
                this.geometryEditPending = false;
                return (null, true);
            }

            this.geometryEditPending = false;
            var edited = this.moving ?? this.editTarget;
            return edited is not null ? (edited, false) : (null, true);
        }

        this.geometryEditPending = false;
        return (null, true);
    }

    private bool ActivePolygonEditHasInsufficientArea()
    {
        if (this.moving?.Kind == AnnotationKind.Polygon)
        {
            return YoloFormat.ComputePolygonArea(this.moving.PolygonPoints) < YoloFormat.MinPolygonArea;
        }

        if (this.editTarget?.Kind == AnnotationKind.Polygon)
        {
            return YoloFormat.ComputePolygonArea(this.editTarget.PolygonPoints) < YoloFormat.MinPolygonArea;
        }

        return false;
    }

    private void RestoreActivePolygonEdit()
    {
        if (this.moving?.Kind == AnnotationKind.Polygon && this.moveStartPolygon is not null)
        {
            RestorePolygon(this.moving.PolygonPoints, this.moveStartPolygon);
        }
        else if (this.editTarget?.Kind == AnnotationKind.Polygon && this.editStartPolygon is not null)
        {
            RestorePolygon(this.editTarget.PolygonPoints, this.editStartPolygon);
        }
    }

    private bool GeometryChanged()
    {
        if (this.moving is not null)
        {
            if (this.moving.Kind == AnnotationKind.Box
                && this.moving.Box is not null
                && this.moveStartBox is not null)
            {
                return !BoxesEqual(this.moving.Box, this.moveStartBox);
            }

            if (this.moving.Kind == AnnotationKind.Polygon && this.moveStartPolygon is not null)
            {
                return !PointsEqual(this.moving.PolygonPoints, this.moveStartPolygon);
            }
        }
        else if (this.editTarget is not null)
        {
            if (this.editTarget.Kind == AnnotationKind.Box
                && this.editTarget.Box is not null
                && this.editStartBox is not null)
            {
                return !BoxesEqual(this.editTarget.Box, this.editStartBox);
            }

            if (this.editTarget.Kind == AnnotationKind.Polygon && this.editStartPolygon is not null)
            {
                return !PointsEqual(this.editTarget.PolygonPoints, this.editStartPolygon);
            }
        }

        return false;
    }

    private static bool BoxesEqual(NormalizedBox a, NormalizedBox b) =>
        Math.Abs(a.X - b.X) < 1e-9
        && Math.Abs(a.Y - b.Y) < 1e-9
        && Math.Abs(a.Width - b.Width) < 1e-9
        && Math.Abs(a.Height - b.Height) < 1e-9;

    private static bool PointsEqual(IReadOnlyList<double> a, IReadOnlyList<double> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (Math.Abs(a[i] - b[i]) >= 1e-9)
            {
                return false;
            }
        }

        return true;
    }

    internal static void ApplyBoxCornerDrag(NormalizedBox box, NormalizedBox start, int corner, Point norm)
    {
        var nx = Clamp01(norm.X);
        var ny = Clamp01(norm.Y);
        var x0 = start.X;
        var y0 = start.Y;
        var x1 = start.X + start.Width;
        var y1 = start.Y + start.Height;
        var minW = Math.Min(MinBoxSize, start.Width);
        var minH = Math.Min(MinBoxSize, start.Height);
        var maxWFromX0 = Math.Max(minW, 1 - x0);
        var maxHFromY0 = Math.Max(minH, 1 - y0);

        switch (corner)
        {
            case 0:
                box.X = Math.Clamp(nx, 0, Math.Max(0, x1 - minW));
                box.Y = Math.Clamp(ny, 0, Math.Max(0, y1 - minH));
                box.Width = x1 - box.X;
                box.Height = y1 - box.Y;
                break;
            case 1:
                box.X = x0;
                box.Y = Math.Clamp(ny, 0, Math.Max(0, y1 - minH));
                box.Width = Math.Clamp(nx - x0, minW, maxWFromX0);
                box.Height = y1 - box.Y;
                break;
            case 2:
                box.X = x0;
                box.Y = y0;
                box.Width = Math.Clamp(nx - x0, minW, maxWFromX0);
                box.Height = Math.Clamp(ny - y0, minH, maxHFromY0);
                break;
            case 3:
                box.X = Math.Clamp(nx, 0, Math.Max(0, x1 - minW));
                box.Y = y0;
                box.Width = x1 - box.X;
                box.Height = Math.Clamp(ny - y0, minH, maxHFromY0);
                break;
        }
    }

    private static void ApplyPolygonVertexDrag(List<double> points, int vertexIndex, Point norm)
    {
        var i = vertexIndex * 2;
        if (i < 0 || i + 1 >= points.Count)
        {
            return;
        }

        points[i] = Clamp01(norm.X);
        points[i + 1] = Clamp01(norm.Y);
    }

    private Annotation? HitTest(Point p)
    {
        if (this.Annotations is null)
        {
            return null;
        }

        for (var i = this.Annotations.Count - 1; i >= 0; i--)
        {
            var ann = this.Annotations[i];
            if (ann.Kind == AnnotationKind.Box && ann.Box is not null)
            {
                if (this.ToView(ann.Box).Contains(p))
                {
                    return ann;
                }
            }
            else if (ann.Kind == AnnotationKind.Polygon && ann.PolygonPoints.Count >= 6
                     && this.PolygonContains(p, ann.PolygonPoints))
            {
                return ann;
            }
        }

        return null;
    }

    private bool PolygonContains(Point p, IReadOnlyList<double> points)
    {
        var bounds = this.PolygonViewBounds(points);
        var inflated = bounds.Inflate(4);
        if (!inflated.Contains(p))
        {
            return false;
        }

        var geo = this.CreatePolygonGeometry(points);
        if (geo.FillContains(p))
        {
            return true;
        }

        return geo.StrokeContains(new Pen(Brushes.Black, 6), p);
    }

    private Rect PolygonViewBounds(IReadOnlyList<double> points)
    {
        var minX = double.PositiveInfinity;
        var minY = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var maxY = double.NegativeInfinity;
        for (var i = 0; i < points.Count; i += 2)
        {
            var vp = this.ToViewPoint(points[i], points[i + 1]);
            minX = Math.Min(minX, vp.X);
            minY = Math.Min(minY, vp.Y);
            maxX = Math.Max(maxX, vp.X);
            maxY = Math.Max(maxY, vp.Y);
        }

        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    private StreamGeometry CreatePolygonGeometry(IReadOnlyList<double> points)
    {
        var geo = new StreamGeometry();
        using (var gc = geo.Open())
        {
            var first = this.ToViewPoint(points[0], points[1]);
            gc.BeginFigure(first, true);
            for (var i = 2; i < points.Count; i += 2)
            {
                gc.LineTo(this.ToViewPoint(points[i], points[i + 1]));
            }

            gc.EndFigure(true);
        }

        return geo;
    }

    private static (double Dx, double Dy) ClampPolygonMoveDelta(IReadOnlyList<double> start, double dx, double dy)
    {
        var minX = double.PositiveInfinity;
        var minY = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var maxY = double.NegativeInfinity;
        for (var i = 0; i < start.Count; i += 2)
        {
            minX = Math.Min(minX, start[i]);
            maxX = Math.Max(maxX, start[i]);
            minY = Math.Min(minY, start[i + 1]);
            maxY = Math.Max(maxY, start[i + 1]);
        }

        dx = Math.Clamp(dx, -minX, 1 - maxX);
        dy = Math.Clamp(dy, -minY, 1 - maxY);
        return (dx, dy);
    }

    private bool HasRenderableImage() =>
        this.Image is { Size: { Width: > 0, Height: > 0 } }
        && this.Bounds.Width > 0
        && this.Bounds.Height > 0;

    private bool TryEnsureImageRect()
    {
        if (!this.HasRenderableImage())
        {
            return false;
        }

        this.imageRect = this.ComputeImageRect();
        return true;
    }

    private Rect ComputeImageRect()
    {
        var (w, h) = this.FittedSize();
        var x = ((this.Bounds.Width - w) / 2) + this.panX;
        var y = ((this.Bounds.Height - h) / 2) + this.panY;
        return new Rect(x, y, w, h);
    }

    private (double Width, double Height) FittedSize()
    {
        if (this.Image is not { Size: { Width: > 0, Height: > 0 } } image)
        {
            return (0, 0);
        }

        var fit = Math.Min(this.Bounds.Width / image.Size.Width, this.Bounds.Height / image.Size.Height);
        var scale = fit * this.zoom;
        return (image.Size.Width * scale, image.Size.Height * scale);
    }

    private void ZoomBy(double factor, Point anchor)
    {
        if (!this.TryEnsureImageRect() || factor <= 0 || double.IsNaN(factor) || double.IsInfinity(factor))
        {
            return;
        }

        var old = this.imageRect;
        var nx = (anchor.X - old.X) / old.Width;
        var ny = (anchor.Y - old.Y) / old.Height;
        var next = Math.Clamp(this.zoom * factor, MinZoom, MaxZoom);
        if (Math.Abs(next - this.zoom) < 1e-6)
        {
            return;
        }

        this.zoom = next;
        var (width, height) = this.FittedSize();
        this.panX = anchor.X - (nx * width) - ((this.Bounds.Width - width) / 2);
        this.panY = anchor.Y - (ny * height) - ((this.Bounds.Height - height) / 2);
        this.ClampPan();
        this.ApplyViewChange(old);
    }

    private Point ZoomAnchor()
    {
        if (this.SelectedAnnotation is { } selected && this.TryEnsureImageRect())
        {
            var center = this.SelectionCenter(selected);
            if (center is { } point)
            {
                return point;
            }
        }

        return new Point(this.Bounds.Width / 2, this.Bounds.Height / 2);
    }

    private Point? SelectionCenter(Annotation ann)
    {
        if (ann.Kind == AnnotationKind.Box && ann.Box is not null)
        {
            return this.ToView(ann.Box).Center;
        }

        if (ann.Kind == AnnotationKind.Polygon && ann.PolygonPoints.Count >= 4)
        {
            return this.PolygonViewBounds(ann.PolygonPoints).Center;
        }

        return null;
    }

    private void ApplyViewChange(Rect oldRect)
    {
        var updated = this.ComputeImageRect();
        this.RemapViewPoints(oldRect, updated);
        this.imageRect = updated;
        this.InvalidateVisual();
        this.ViewTransformChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RemapViewPoints(Rect oldRect, Rect newRect)
    {
        if (oldRect.Width <= 0 || oldRect.Height <= 0 || newRect.Width <= 0 || newRect.Height <= 0)
        {
            return;
        }

        for (var i = 0; i < this.polygonDraft.Count; i++)
        {
            this.polygonDraft[i] = MapPoint(this.polygonDraft[i], oldRect, newRect);
        }

        if (this.polygonCursor is { } cursor)
        {
            this.polygonCursor = MapPoint(cursor, oldRect, newRect);
        }

        if (this.dragStart is { } start)
        {
            this.dragStart = MapPoint(start, oldRect, newRect);
        }

        if (this.dragCurrent is { } current)
        {
            this.dragCurrent = MapPoint(current, oldRect, newRect);
        }

        this.moveStart = MapPoint(this.moveStart, oldRect, newRect);
    }

    private static Point MapPoint(Point p, Rect oldRect, Rect newRect)
    {
        var nx = (p.X - oldRect.X) / oldRect.Width;
        var ny = (p.Y - oldRect.Y) / oldRect.Height;
        return new Point(newRect.X + (nx * newRect.Width), newRect.Y + (ny * newRect.Height));
    }

    private void BeginPan(IPointer pointer, Point origin)
    {
        this.panning = true;
        this.panDragOrigin = origin;
        this.panDragStartX = this.panX;
        this.panDragStartY = this.panY;
        this.capturedPanPointer = pointer;
        pointer.Capture(this);
    }

    private void CancelPan()
    {
        this.panning = false;
        this.panDragOrigin = null;
        var pointer = this.capturedPanPointer;
        this.capturedPanPointer = null;
        if (pointer is not null && pointer.Captured == this)
        {
            pointer.Capture(null);
        }
    }

    private void SetOffset(bool horizontal, double scroll)
    {
        if (!this.TryEnsureImageRect())
        {
            return;
        }

        var old = this.imageRect;
        var previousX = this.panX;
        var previousY = this.panY;
        var (width, height) = this.FittedSize();
        if (horizontal)
        {
            var maximum = Math.Max(0, width - this.Bounds.Width);
            this.panX = ((width - this.Bounds.Width) / 2) - Math.Clamp(scroll, 0, maximum);
        }
        else
        {
            var maximum = Math.Max(0, height - this.Bounds.Height);
            this.panY = ((height - this.Bounds.Height) / 2) - Math.Clamp(scroll, 0, maximum);
        }

        this.ClampPan();
        if (Math.Abs(this.panX - previousX) < 1e-4 && Math.Abs(this.panY - previousY) < 1e-4)
        {
            return;
        }

        this.ApplyViewChange(old);
    }

    private double MeasuredExtent(bool horizontal)
    {
        if (!this.HasRenderableImage())
        {
            return 0;
        }

        var (width, height) = this.FittedSize();
        return horizontal ? width : height;
    }

    private bool HasScrollableOverflow()
    {
        if (!this.HasRenderableImage())
        {
            return false;
        }

        var (width, height) = this.FittedSize();
        return width > this.Bounds.Width || height > this.Bounds.Height;
    }

    private static double ScrollFromPan(double pan, double view, double size)
    {
        if (size <= view)
        {
            return 0;
        }

        return ((size - view) / 2) - pan;
    }

    private void ClampPan()
    {
        if (!this.HasRenderableImage())
        {
            this.panX = 0;
            this.panY = 0;
            return;
        }

        var (width, height) = this.FittedSize();
        this.panX = ClampPanAxis(this.panX, this.Bounds.Width, width);
        this.panY = ClampPanAxis(this.panY, this.Bounds.Height, height);
    }

    private static double ClampPanAxis(double pan, double view, double size)
    {
        var overflow = size - view;
        if (overflow <= 0)
        {
            return 0;
        }

        var limit = overflow / 2;
        return Math.Clamp(pan, -limit, limit);
    }

    private Point ToNormalized(Point p)
    {
        var x = (p.X - this.imageRect.X) / this.imageRect.Width;
        var y = (p.Y - this.imageRect.Y) / this.imageRect.Height;
        return new Point(Clamp01(x), Clamp01(y));
    }

    private Point ToViewPoint(double nx, double ny)
        => new(this.imageRect.X + (nx * this.imageRect.Width), this.imageRect.Y + (ny * this.imageRect.Height));

    private Rect ToView(NormalizedBox box)
        => new(
            this.imageRect.X + (box.X * this.imageRect.Width),
            this.imageRect.Y + (box.Y * this.imageRect.Height),
            box.Width * this.imageRect.Width,
            box.Height * this.imageRect.Height);

    private IBrush BrushForClass(int classId)
    {
        var hex = this.LabelClasses?.FirstOrDefault(c => c.Id == classId)?.ColorArgb;
        return BrushForHex(hex);
    }

    private void WatchCollection(ref INotifyCollectionChanged? watched, object? value)
    {
        if (watched is not null)
        {
            watched.CollectionChanged -= this.OnCollectionChanged;
            watched = null;
        }

        if (this.isAttachedToVisualTree && value is INotifyCollectionChanged next)
        {
            next.CollectionChanged += this.OnCollectionChanged;
            watched = next;
        }

        this.RequestRedraw();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (ReferenceEquals(sender, this.watchedAnnotations) || ReferenceEquals(sender, this.watchedClasses))
        {
            this.CloseActiveClassMenu();
        }

        this.RequestRedraw();
    }

    private void RequestRedraw()
    {
        this.VisualInvalidated?.Invoke(this, EventArgs.Empty);
        this.InvalidateVisual();
    }

    private static IBrush BrushForHex(string? hex)
    {
        if (!string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out var color))
        {
            return new SolidColorBrush(color);
        }

        return new SolidColorBrush(Color.Parse("#FF4FC3F7"));
    }

    private static double Clamp01(double v) => Math.Clamp(v, 0, 1);

    private static SolidColorBrush SemiTransparentFill(IBrush brush, byte alpha = 64)
    {
        if (brush is SolidColorBrush solid)
        {
            return new SolidColorBrush(Color.FromArgb(alpha, solid.Color.R, solid.Color.G, solid.Color.B));
        }

        return new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255));
    }
}
