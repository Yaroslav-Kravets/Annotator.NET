// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.Globalization;
using Annotator.NET.Models;

public static class YoloFormat
{
    public static (double Cx, double Cy, double W, double H) BoxToYoloDetect(NormalizedBox box)
    {
        var cx = box.X + (box.Width / 2.0);
        var cy = box.Y + (box.Height / 2.0);
        return (cx, cy, box.Width, box.Height);
    }

    public static NormalizedBox YoloDetectToBox(double cx, double cy, double w, double h)
        => new()
        {
            X = cx - (w / 2.0),
            Y = cy - (h / 2.0),
            Width = w,
            Height = h,
        };

    public static NormalizedBox PolygonToBoundingBox(IReadOnlyList<double> points)
    {
        if (points.Count < 4)
        {
            return new NormalizedBox();
        }

        var xs = new List<double>();
        var ys = new List<double>();
        for (var i = 0; i + 1 < points.Count; i += 2)
        {
            xs.Add(points[i]);
            ys.Add(points[i + 1]);
        }

        var minX = xs.Min();
        var maxX = xs.Max();
        var minY = ys.Min();
        var maxY = ys.Max();
        return new NormalizedBox
        {
            X = minX,
            Y = minY,
            Width = maxX - minX,
            Height = maxY - minY,
        };
    }

    public static List<double> BoxToPolygon(NormalizedBox box)
        => new()
        {
            box.X, box.Y,
            box.X + box.Width, box.Y,
            box.X + box.Width, box.Y + box.Height,
            box.X, box.Y + box.Height,
        };

    public static string FormatDetectLine(int classId, NormalizedBox box)
    {
        var (cx, cy, w, h) = BoxToYoloDetect(box);
        return string.Join(
            ' ',
            classId.ToString(CultureInfo.InvariantCulture),
            F(cx),
            F(cy),
            F(w),
            F(h));
    }

    public static string FormatSegmentLine(int classId, IReadOnlyList<double> points)
    {
        var parts = new List<string> { classId.ToString(CultureInfo.InvariantCulture) };
        foreach (var p in points)
        {
            parts.Add(F(p));
        }

        return string.Join(' ', parts);
    }

    public static bool TryParseLine(string line, out int classId, out Annotation annotation)
    {
        annotation = new Annotation();
        classId = 0;
        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5)
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out classId))
        {
            return false;
        }

        var values = new double[parts.Length - 1];
        for (var i = 1; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i - 1]))
            {
                return false;
            }
        }

        annotation.ClassId = classId;
        if (values.Length == 4)
        {
            annotation.Kind = AnnotationKind.Box;
            annotation.Box = YoloDetectToBox(values[0], values[1], values[2], values[3]);
            return true;
        }

        if (values.Length >= 6 && values.Length % 2 == 0)
        {
            annotation.Kind = AnnotationKind.Polygon;
            annotation.PolygonPoints = values.ToList();
            return true;
        }

        return false;
    }

    private static string F(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
}
