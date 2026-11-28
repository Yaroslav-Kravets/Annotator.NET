using System.Collections.Specialized;
using Annotator.NET.Models;
using Annotator.NET.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Annotator.NET.Views;

public class AnnotationCanvas : Control
{
    private const double HandleHitRadius = 8;
    private const double MinBoxSize = 0.005;
    private const double HandleDrawRadius = 5;
    private const double CloseSnapRadiusPixels = 14;
    private const double CloseSnapFirstHandleRadius = 8;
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
        AvaloniaProperty.Register<AnnotationCanvas, Annotation?>(nameof(SelectedAnnotation));

    public event EventHandler<Annotation>? AnnotationCreated;
    public event EventHandler<Annotation?>? SelectionChanged;
    public event EventHandler<AnnotationClassChangedEventArgs>? AnnotationClassChanged;

    private Rect _imageRect;
    private Point? _dragStart;
    private Point? _dragCurrent;
    private readonly List<Point> _polygonDraft = new();
    private Point? _polygonCursor;
    private Annotation? _moving;
    private Point _moveStart;
    private NormalizedBox? _moveStartBox;
    private List<double>? _moveStartPolygon;
    private int _editHandleIndex = -1;
    private Annotation? _editTarget;
    private NormalizedBox? _editStartBox;
    private bool _polygonSuppressPressUntilRelease;

    public Bitmap? Image
    {
        get => GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    public IList<Annotation>? Annotations
    {
        get => GetValue(AnnotationsProperty);
        set => SetValue(AnnotationsProperty, value);
    }

    public EditorTool Tool
    {
        get => GetValue(ToolProperty);
        set => SetValue(ToolProperty, value);
    }

    public int ClassId
    {
        get => GetValue(ClassIdProperty);
        set => SetValue(ClassIdProperty, value);
    }

    public IList<LabelClass>? LabelClasses
    {
        get => GetValue(LabelClassesProperty);
        set => SetValue(LabelClassesProperty, value);
    }

    public Annotation? SelectedAnnotation
    {
        get => GetValue(SelectedAnnotationProperty);
        set => SetValue(SelectedAnnotationProperty, value);
    }

    static AnnotationCanvas()
    {
        AnnotationsProperty.Changed.AddClassHandler<AnnotationCanvas>((c, _) => c.InvalidateVisual());
        ImageProperty.Changed.AddClassHandler<AnnotationCanvas>((c, _) => c.InvalidateVisual());
        AffectsRender<AnnotationCanvas>(ToolProperty, ClassIdProperty, SelectedAnnotationProperty);
        ToolProperty.Changed.AddClassHandler<AnnotationCanvas>((c, e) =>
        {
            if (e.NewValue is not EditorTool.Polygon)
                c._polygonCursor = null;
        });
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Focusable = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var p = e.GetPosition(this);
        if (!TryEnsureImageRect() || !_imageRect.Contains(p))
            return;

        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            var hit = HitTest(p);
            if (hit is null)
                return;

            SelectedAnnotation = hit;
            SelectionChanged?.Invoke(this, hit);
            ShowChangeClassMenu(hit);
            e.Handled = true;
            return;
        }

        if (Tool == EditorTool.Select)
        {
            _editTarget = null;
            _editHandleIndex = -1;
            _editStartBox = null;
            _moving = null;
            _moveStartPolygon = null;
            _moveStartBox = null;

            if (TryHitHandleOnAnnotations(p, out var handleAnn, out var handleIndex) && handleAnn is not null)
            {
                SelectedAnnotation = handleAnn;
                SelectionChanged?.Invoke(this, handleAnn);
                _editTarget = handleAnn;
                _editHandleIndex = handleIndex;
                if (handleAnn.Kind == AnnotationKind.Box && handleAnn.Box is not null)
                {
                    _editStartBox = new NormalizedBox
                    {
                        X = handleAnn.Box.X,
                        Y = handleAnn.Box.Y,
                        Width = handleAnn.Box.Width,
                        Height = handleAnn.Box.Height
                    };
                }
            }
            else
            {
                var hit = HitTest(p);
                SelectedAnnotation = hit;
                SelectionChanged?.Invoke(this, hit);
                if (hit?.Kind == AnnotationKind.Box && hit.Box is not null)
                {
                    _moving = hit;
                    _moveStart = p;
                    _moveStartBox = new NormalizedBox
                    {
                        X = hit.Box.X,
                        Y = hit.Box.Y,
                        Width = hit.Box.Width,
                        Height = hit.Box.Height
                    };
                }
                else if (hit?.Kind == AnnotationKind.Polygon && hit.PolygonPoints.Count >= 6)
                {
                    _moving = hit;
                    _moveStart = p;
                    _moveStartPolygon = hit.PolygonPoints.ToList();
                }
            }

            InvalidateVisual();
            return;
        }

        if (Tool == EditorTool.Box)
        {
            _dragStart = p;
            _dragCurrent = p;
            return;
        }

        if (Tool == EditorTool.Polygon)
        {
            if (_polygonSuppressPressUntilRelease)
                return;

            if (e.ClickCount >= 2 && _polygonDraft.Count >= 3)
            {
                FinishPolygonFromPointer();
                return;
            }

            if (_polygonDraft.Count >= 3 && IsWithinCloseSnap(p, _polygonDraft[0]))
            {
                FinishPolygonFromPointer();
                return;
            }

            _polygonDraft.Add(p);
            InvalidateVisual();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (Tool == EditorTool.Box && _dragStart is not null)
        {
            _dragCurrent = p;
            InvalidateVisual();
            return;
        }

        if (Tool == EditorTool.Select && _editTarget is not null && _editHandleIndex >= 0)
        {
            var norm = ToNormalized(p);
            if (_editTarget.Kind == AnnotationKind.Box && _editTarget.Box is not null && _editStartBox is not null)
                ApplyBoxCornerDrag(_editTarget.Box, _editStartBox, _editHandleIndex, norm);
            else if (_editTarget.Kind == AnnotationKind.Polygon)
                ApplyPolygonVertexDrag(_editTarget.PolygonPoints, _editHandleIndex, norm);

            InvalidateVisual();
            return;
        }

        if (Tool == EditorTool.Select && _moving is not null)
        {
            var startNorm = ToNormalized(_moveStart);
            var curNorm = ToNormalized(p);
            var dx = curNorm.X - startNorm.X;
            var dy = curNorm.Y - startNorm.Y;

            if (_moving.Kind == AnnotationKind.Box && _moveStartBox is not null && _moving.Box is not null)
            {
                _moving.Box.X = Clamp01(_moveStartBox.X + dx);
                _moving.Box.Y = Clamp01(_moveStartBox.Y + dy);
                _moving.Box.Width = _moveStartBox.Width;
                _moving.Box.Height = _moveStartBox.Height;
            }
            else if (_moving.Kind == AnnotationKind.Polygon && _moveStartPolygon is not null)
            {
                var (cdx, cdy) = ClampPolygonMoveDelta(_moveStartPolygon, dx, dy);
                for (var i = 0; i < _moveStartPolygon.Count; i += 2)
                {
                    _moving.PolygonPoints[i] = _moveStartPolygon[i] + cdx;
                    _moving.PolygonPoints[i + 1] = _moveStartPolygon[i + 1] + cdy;
                }
            }

            InvalidateVisual();
            return;
        }

        if (Tool == EditorTool.Polygon && TryEnsureImageRect())
        {
            _polygonCursor = _imageRect.Contains(p) ? p : null;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _polygonSuppressPressUntilRelease = false;
        if (Tool == EditorTool.Box && _dragStart is not null && _dragCurrent is not null)
        {
            var a = ToNormalized(_dragStart.Value);
            var b = ToNormalized(_dragCurrent.Value);
            var x = Math.Min(a.X, b.X);
            var y = Math.Min(a.Y, b.Y);
            var w = Math.Abs(a.X - b.X);
            var h = Math.Abs(a.Y - b.Y);
            if (w > 0.005 && h > 0.005)
            {
                var ann = new Annotation
                {
                    ClassId = ClassId,
                    Kind = AnnotationKind.Box,
                    Box = new NormalizedBox { X = x, Y = y, Width = w, Height = h }
                };
                PublishNewAnnotation(ann);
            }
        }

        _dragStart = null;
        _dragCurrent = null;
        _moving = null;
        _moveStartBox = null;
        _moveStartPolygon = null;
        _editTarget = null;
        _editHandleIndex = -1;
        _editStartBox = null;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Enter && Tool == EditorTool.Polygon)
            FinishPolygon();
        if (e.Key == Key.Escape)
        {
            _polygonDraft.Clear();
            _polygonCursor = null;
            _dragStart = null;
            _dragCurrent = null;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        if (Image is null)
            return;

        _imageRect = ComputeImageRect();
        context.DrawImage(Image, new Rect(Image.Size), _imageRect);

        if (Annotations is not null)
        {
            foreach (var ann in Annotations)
                DrawAnnotation(context, ann, ann == SelectedAnnotation);
        }

        if (Tool == EditorTool.Box && _dragStart is not null && _dragCurrent is not null)
            DrawDraftBox(context, _dragStart.Value, _dragCurrent.Value);

        if (Tool == EditorTool.Polygon && (_polygonDraft.Count > 0 || _polygonCursor is not null))
            DrawDraftPolygon(context);
    }

    private void DrawAnnotation(DrawingContext ctx, Annotation ann, bool selected)
    {
        var color = BrushForClass(ann.ClassId);
        var pen = new Pen(color, selected ? 3 : 2);
        if (ann.Kind == AnnotationKind.Box && ann.Box is not null)
        {
            var r = ToView(ann.Box);
            ctx.DrawRectangle(SemiTransparentFill(color), pen, r);
        }
        else if (ann.Kind == AnnotationKind.Polygon && ann.PolygonPoints.Count >= 4)
        {
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                var first = ToViewPoint(ann.PolygonPoints[0], ann.PolygonPoints[1]);
                gc.BeginFigure(first, true);
                for (var i = 2; i < ann.PolygonPoints.Count; i += 2)
                    gc.LineTo(ToViewPoint(ann.PolygonPoints[i], ann.PolygonPoints[i + 1]));
                gc.EndFigure(true);
            }
            ctx.DrawGeometry(SemiTransparentFill(color), pen, geo);
        }

        if (selected && Tool == EditorTool.Select)
            DrawSelectionHandles(ctx, ann);
    }

    private void DrawSelectionHandles(DrawingContext ctx, Annotation ann)
    {
        var outline = new Pen(Brushes.Black, 1);
        foreach (var pt in GetHandlePoints(ann))
            ctx.DrawEllipse(Brushes.White, outline, pt, HandleDrawRadius, HandleDrawRadius);
    }

    private void DrawDraftBox(DrawingContext ctx, Point a, Point b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        var w = Math.Abs(a.X - b.X);
        var h = Math.Abs(a.Y - b.Y);
        if (w < 2 || h < 2)
            return;

        var rect = new Rect(x, y, w, h);
        var dashedPen = new Pen(Brushes.White, 1, dashStyle: new DashStyle(new[] { 4.0, 4.0 }, 0));
        ctx.DrawRectangle(SemiTransparentFill(Brushes.White), dashedPen, rect);

        foreach (var corner in new[] { new Point(x, y), new Point(x + w, y), new Point(x + w, y + h), new Point(x, y + h) })
            ctx.DrawEllipse(Brushes.White, null, corner, 4, 4);
    }

    private void DrawDraftPolygon(DrawingContext ctx)
    {
        var pen = new Pen(Brushes.White, 2);
        var dashedPen = new Pen(Brushes.White, 1, dashStyle: new DashStyle(new[] { 4.0, 4.0 }, 0));
        for (var i = 0; i < _polygonDraft.Count - 1; i++)
            ctx.DrawLine(pen, _polygonDraft[i], _polygonDraft[i + 1]);

        var nearFirst = _polygonCursor is { } hover &&
                        _polygonDraft.Count >= 3 &&
                        IsWithinCloseSnap(hover, _polygonDraft[0]);

        for (var i = 0; i < _polygonDraft.Count; i++)
        {
            var pt = _polygonDraft[i];
            if (i == 0 && nearFirst)
            {
                var outline = new Pen(Brushes.Black, 1);
                ctx.DrawEllipse(CloseSnapHighlightFill, outline, pt, CloseSnapFirstHandleRadius, CloseSnapFirstHandleRadius);
            }
            else
                ctx.DrawEllipse(Brushes.White, null, pt, 4, 4);
        }

        if (_polygonCursor is not { } cursor)
            return;

        if (_polygonDraft.Count == 0)
        {
            ctx.DrawEllipse(Brushes.White, null, cursor, 4, 4);
            return;
        }

        ctx.DrawLine(dashedPen, _polygonDraft[^1], cursor);

        if (nearFirst)
            ctx.DrawLine(dashedPen, cursor, _polygonDraft[0]);
    }

    private static bool IsWithinCloseSnap(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy) < CloseSnapRadiusPixels;
    }

    private void ShowChangeClassMenu(Annotation ann)
    {
        if (LabelClasses is null || LabelClasses.Count == 0)
            return;

        var menu = new ContextMenu();
        foreach (var cls in LabelClasses)
        {
            var classId = cls.Id;
            var item = new MenuItem
            {
                Header = cls.Name,
                IsChecked = classId == ann.ClassId,
            };
            item.Click += (_, _) =>
            {
                if (classId != ann.ClassId)
                    AnnotationClassChanged?.Invoke(this, new AnnotationClassChangedEventArgs(ann, classId));
            };
            menu.Items.Add(item);
        }

        menu.PlacementTarget = this;
        menu.Open(this);
    }

    private void FinishPolygonFromPointer()
    {
        FinishPolygon();
        _polygonSuppressPressUntilRelease = true;
    }

    private void FinishPolygon()
    {
        if (_polygonDraft.Count < 3)
            return;
        var pts = new List<double>();
        foreach (var p in _polygonDraft)
        {
            var n = ToNormalized(p);
            pts.Add(n.X);
            pts.Add(n.Y);
        }
        var ann = new Annotation { ClassId = ClassId, Kind = AnnotationKind.Polygon, PolygonPoints = pts };
        _polygonDraft.Clear();
        _polygonCursor = null;
        PublishNewAnnotation(ann);
        InvalidateVisual();
    }

    private void PublishNewAnnotation(Annotation ann)
    {
        AnnotationCreated?.Invoke(this, ann);
        SelectedAnnotation = ann;
        SelectionChanged?.Invoke(this, ann);
        ShowChangeClassMenu(ann);
    }

    private bool TryHitHandleOnAnnotations(Point p, out Annotation? ann, out int handleIndex)
    {
        ann = null;
        handleIndex = -1;
        if (Annotations is null)
            return false;

        for (var i = Annotations.Count - 1; i >= 0; i--)
        {
            var candidate = Annotations[i];
            if (TryHitHandle(p, candidate, out var idx))
            {
                ann = candidate;
                handleIndex = idx;
                return true;
            }
        }

        return false;
    }

    private bool TryHitHandle(Point p, Annotation ann, out int handleIndex)
    {
        handleIndex = -1;
        var handles = GetHandlePoints(ann);
        var bestDist = double.MaxValue;
        for (var i = 0; i < handles.Count; i++)
        {
            var dx = p.X - handles[i].X;
            var dy = p.Y - handles[i].Y;
            var dist = Math.Sqrt(dx * dx + dy * dy);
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
            var r = ToView(ann.Box);
            points.Add(new Point(r.X, r.Y));
            points.Add(new Point(r.Right, r.Y));
            points.Add(new Point(r.Right, r.Bottom));
            points.Add(new Point(r.X, r.Bottom));
        }
        else if (ann.Kind == AnnotationKind.Polygon)
        {
            for (var i = 0; i < ann.PolygonPoints.Count; i += 2)
                points.Add(ToViewPoint(ann.PolygonPoints[i], ann.PolygonPoints[i + 1]));
        }

        return points;
    }

    private static void ApplyBoxCornerDrag(NormalizedBox box, NormalizedBox start, int corner, Point norm)
    {
        var nx = Clamp01(norm.X);
        var ny = Clamp01(norm.Y);
        var x0 = start.X;
        var y0 = start.Y;
        var x1 = start.X + start.Width;
        var y1 = start.Y + start.Height;

        switch (corner)
        {
            case 0:
                box.X = Math.Clamp(nx, 0, x1 - MinBoxSize);
                box.Y = Math.Clamp(ny, 0, y1 - MinBoxSize);
                box.Width = x1 - box.X;
                box.Height = y1 - box.Y;
                break;
            case 1:
                box.X = x0;
                box.Y = Math.Clamp(ny, 0, y1 - MinBoxSize);
                box.Width = Math.Clamp(nx - x0, MinBoxSize, 1 - x0);
                box.Height = y1 - box.Y;
                break;
            case 2:
                box.X = x0;
                box.Y = y0;
                box.Width = Math.Clamp(nx - x0, MinBoxSize, 1 - x0);
                box.Height = Math.Clamp(ny - y0, MinBoxSize, 1 - y0);
                break;
            case 3:
                box.X = Math.Clamp(nx, 0, x1 - MinBoxSize);
                box.Y = y0;
                box.Width = x1 - box.X;
                box.Height = Math.Clamp(ny - y0, MinBoxSize, 1 - y0);
                break;
        }
    }

    private static void ApplyPolygonVertexDrag(List<double> points, int vertexIndex, Point norm)
    {
        var i = vertexIndex * 2;
        if (i < 0 || i + 1 >= points.Count)
            return;
        points[i] = Clamp01(norm.X);
        points[i + 1] = Clamp01(norm.Y);
    }

    private Annotation? HitTest(Point p)
    {
        if (Annotations is null)
            return null;
        for (var i = Annotations.Count - 1; i >= 0; i--)
        {
            var ann = Annotations[i];
            if (ann.Kind == AnnotationKind.Box && ann.Box is not null)
            {
                if (ToView(ann.Box).Contains(p))
                    return ann;
            }
            else if (ann.Kind == AnnotationKind.Polygon && ann.PolygonPoints.Count >= 6
                     && PolygonContains(p, ann.PolygonPoints))
                return ann;
        }
        return null;
    }

    private bool PolygonContains(Point p, IReadOnlyList<double> points)
    {
        var bounds = PolygonViewBounds(points);
        var inflated = bounds.Inflate(4);
        if (!inflated.Contains(p))
            return false;

        var geo = CreatePolygonGeometry(points);
        if (geo.FillContains(p))
            return true;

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
            var vp = ToViewPoint(points[i], points[i + 1]);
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
            var first = ToViewPoint(points[0], points[1]);
            gc.BeginFigure(first, true);
            for (var i = 2; i < points.Count; i += 2)
                gc.LineTo(ToViewPoint(points[i], points[i + 1]));
            gc.EndFigure(true);
        }

        return geo;
    }

    private static (double dx, double dy) ClampPolygonMoveDelta(IReadOnlyList<double> start, double dx, double dy)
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

    private bool TryEnsureImageRect()
    {
        if (Image is null || Bounds.Width <= 0 || Bounds.Height <= 0)
            return false;
        _imageRect = ComputeImageRect();
        return true;
    }

    private Rect ComputeImageRect()
    {
        var imgW = Image!.Size.Width;
        var imgH = Image.Size.Height;
        var cw = Bounds.Width;
        var ch = Bounds.Height;
        var scale = Math.Min(cw / imgW, ch / imgH);
        var w = imgW * scale;
        var h = imgH * scale;
        var x = (cw - w) / 2;
        var y = (ch - h) / 2;
        return new Rect(x, y, w, h);
    }

    private Point ToNormalized(Point p)
    {
        var x = (p.X - _imageRect.X) / _imageRect.Width;
        var y = (p.Y - _imageRect.Y) / _imageRect.Height;
        return new Point(Clamp01(x), Clamp01(y));
    }

    private Point ToViewPoint(double nx, double ny)
        => new(_imageRect.X + nx * _imageRect.Width, _imageRect.Y + ny * _imageRect.Height);

    private Rect ToView(NormalizedBox box)
        => new(
            _imageRect.X + box.X * _imageRect.Width,
            _imageRect.Y + box.Y * _imageRect.Height,
            box.Width * _imageRect.Width,
            box.Height * _imageRect.Height);

    private IBrush BrushForClass(int classId)
    {
        var hex = LabelClasses?.FirstOrDefault(c => c.Id == classId)?.ColorArgb ?? "#FF4FC3F7";
        return new SolidColorBrush(Color.Parse(hex));
    }

    private static double Clamp01(double v) => Math.Clamp(v, 0, 1);

    private static SolidColorBrush SemiTransparentFill(IBrush brush, byte alpha = 64)
    {
        if (brush is SolidColorBrush solid)
            return new SolidColorBrush(Color.FromArgb(alpha, solid.Color.R, solid.Color.G, solid.Color.B));
        return new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255));
    }
}
