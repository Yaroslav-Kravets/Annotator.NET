// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.Reflection;
using Annotator.NET.Models;
using Annotator.NET.Views;
using Avalonia;
using Xunit;

public class AnnotationCanvasBoxResizeTests
{
    private static readonly MethodInfo ApplyBoxCornerDrag = typeof(AnnotationCanvas).GetMethod(
        "ApplyBoxCornerDrag",
        BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("ApplyBoxCornerDrag not found.");

    [Fact]
    public void Corner_drag_on_tiny_box_at_origin_does_not_throw()
    {
        var start = new NormalizedBox { X = 0, Y = 0, Width = 0.003, Height = 0.003 };
        var box = CloneBox(start);

        var ex = Record.Exception(() =>
            InvokeCornerDrag(box, start, corner: 0, norm: new Point(0.5, 0.5)));

        Assert.Null(ex);
        Assert.True(box.Width > 0);
        Assert.True(box.Height > 0);
        Assert.InRange(box.Width, 0, start.Width);
        Assert.InRange(box.Height, 0, start.Height);
    }

    [Fact]
    public void Corner_drag_on_box_flush_to_right_edge_does_not_throw()
    {
        var start = new NormalizedBox { X = 0.998, Y = 0.2, Width = 0.002, Height = 0.05 };
        var box = CloneBox(start);

        var ex = Record.Exception(() =>
            InvokeCornerDrag(box, start, corner: 2, norm: new Point(0.5, 0.8)));

        Assert.Null(ex);
        Assert.True(box.Width > 0);
        Assert.True(box.Height > 0);
    }

    private static void InvokeCornerDrag(NormalizedBox box, NormalizedBox start, int corner, Point norm)
    {
        ApplyBoxCornerDrag.Invoke(null, new object?[] { box, start, corner, norm });
    }

    private static NormalizedBox CloneBox(NormalizedBox source) =>
        new()
        {
            X = source.X,
            Y = source.Y,
            Width = source.Width,
            Height = source.Height,
        };
}
