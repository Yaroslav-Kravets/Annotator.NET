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
    public const double MinPolygonArea = 1e-9;

    internal const double BoundsEpsilon = 1e-9;

    private const double RoundingEpsilon = 1e-5;

    public static (double Cx, double Cy, double W, double H) BoxToYoloDetect(NormalizedBox box)
    {
        ArgumentNullException.ThrowIfNull(box);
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
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < 4 || points.Count % 2 != 0)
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

    public static double ComputePolygonArea(IReadOnlyList<double> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        double sum = 0;
        var count = points.Count / 2;
        for (var i = 0; i < count; i++)
        {
            var next = (i + 1) % count;
            var x1 = points[i * 2];
            var y1 = points[(i * 2) + 1];
            var x2 = points[next * 2];
            var y2 = points[(next * 2) + 1];
            sum += (x1 * y2) - (x2 * y1);
        }

        return Math.Abs(sum) * 0.5;
    }

    public static List<double> BoxToPolygon(NormalizedBox box)
    {
        ArgumentNullException.ThrowIfNull(box);
        return new List<double>
        {
            box.X, box.Y,
            box.X + box.Width, box.Y,
            box.X + box.Width, box.Y + box.Height,
            box.X, box.Y + box.Height,
        };
    }

    public static string FormatDetectLine(int classId, NormalizedBox box)
    {
        ArgumentNullException.ThrowIfNull(box);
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
        ArgumentNullException.ThrowIfNull(points);
        var parts = new List<string> { classId.ToString(CultureInfo.InvariantCulture) };
        foreach (var p in points)
        {
            parts.Add(F(p));
        }

        return string.Join(' ', parts);
    }

    public static bool TryFormatDetectLine(int classId, NormalizedBox? box, out string line)
    {
        line = string.Empty;
        if (classId < 0 || !TryNormalizeBox(box, out var normalized))
        {
            return false;
        }

        var formatted = FormatDetectLine(classId, normalized);
        if (!TryParseLine(formatted, out var parsedClassId, out var parsed)
            || parsedClassId != classId
            || parsed.Kind != AnnotationKind.Box)
        {
            return false;
        }

        line = formatted;
        return true;
    }

    public static bool TryFormatSegmentLine(int classId, IReadOnlyList<double>? points, out string line)
    {
        line = string.Empty;
        if (classId < 0 || !IsValidPolygon(points))
        {
            return false;
        }

        var formatted = FormatSegmentLine(classId, points!);
        if (!TryParseLine(formatted, out var parsedClassId, out var parsed)
            || parsedClassId != classId
            || parsed.Kind != AnnotationKind.Polygon)
        {
            return false;
        }

        line = formatted;
        return true;
    }

    public static bool TryParseLine(string line, out int classId, out Annotation annotation)
        => TryParseLine(line, out classId, out annotation, out _);

    public static bool TryParseLine(
        string line,
        out int classId,
        out Annotation annotation,
        out string? errorReason)
    {
        ArgumentNullException.ThrowIfNull(line);
        annotation = new Annotation();
        classId = 0;
        errorReason = null;

        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5)
        {
            errorReason = "expected class id followed by at least 4 coordinates";
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out classId)
            || classId < 0)
        {
            errorReason = $"invalid class id '{parts[0]}'";
            return false;
        }

        var values = new double[parts.Length - 1];
        for (var i = 1; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                || !double.IsFinite(parsed))
            {
                errorReason = $"invalid coordinate '{parts[i]}'";
                return false;
            }

            values[i - 1] = parsed;
        }

        annotation.ClassId = classId;
        if (values.Length == 4)
        {
            return TryBuildBoxAnnotation(values, annotation, out errorReason);
        }

        if (values.Length >= 6 && values.Length % 2 == 0)
        {
            return TryBuildPolygonAnnotation(values, annotation, out errorReason);
        }

        errorReason = values.Length % 2 != 0
            ? "polygon line must have an even number of coordinates"
            : "polygon requires at least 3 points (6 coordinates)";
        return false;
    }

    internal static bool TryNormalizeBox(NormalizedBox? box, out NormalizedBox normalized)
    {
        if (box is null
            || !IsUnitCoordinate(box.X)
            || !IsUnitCoordinate(box.Y)
            || !IsUnitCoordinate(box.Width)
            || !IsUnitCoordinate(box.Height)
            || box.Width <= 0.0
            || box.Height <= 0.0)
        {
            normalized = new NormalizedBox();
            return false;
        }

        var rawRight = box.X + box.Width;
        var rawBottom = box.Y + box.Height;
        if (!double.IsFinite(rawRight)
            || !double.IsFinite(rawBottom)
            || rawRight > 1.0 + BoundsEpsilon
            || rawBottom > 1.0 + BoundsEpsilon)
        {
            normalized = new NormalizedBox();
            return false;
        }

        var right = Math.Min(1.0, rawRight);
        var bottom = Math.Min(1.0, rawBottom);
        var width = right - box.X;
        var height = bottom - box.Y;
        if (width <= 0.0 || height <= 0.0)
        {
            normalized = new NormalizedBox();
            return false;
        }

        normalized = new NormalizedBox
        {
            X = box.X,
            Y = box.Y,
            Width = width,
            Height = height,
        };
        return true;
    }

    internal static bool IsValidPolygon(IReadOnlyList<double>? points)
    {
        if (points is null || points.Count < 6 || points.Count % 2 != 0)
        {
            return false;
        }

        for (var i = 0; i < points.Count; i++)
        {
            if (!IsUnitCoordinate(points[i]))
            {
                return false;
            }
        }

        return ComputePolygonArea(points) >= MinPolygonArea;
    }

    private static bool IsUnitCoordinate(double value) =>
        double.IsFinite(value) && value >= 0.0 && value <= 1.0;

    private static bool TryBuildBoxAnnotation(double[] values, Annotation annotation, out string? errorReason)
    {
        var cx = values[0];
        var cy = values[1];
        var w = values[2];
        var h = values[3];
        if (w <= 0 || h <= 0)
        {
            errorReason = "box width and height must be positive";
            return false;
        }

        var box = YoloDetectToBox(cx, cy, w, h);
        var x2 = box.X + box.Width;
        var y2 = box.Y + box.Height;
        if (!TryClamp01(box.X, out var clampedX1)
            || !TryClamp01(box.Y, out var clampedY1)
            || !TryClamp01(x2, out var clampedX2)
            || !TryClamp01(y2, out var clampedY2))
        {
            errorReason = "box coordinates are outside [0, 1]";
            return false;
        }

        var clampedW = clampedX2 - clampedX1;
        var clampedH = clampedY2 - clampedY1;
        if (clampedW <= 0 || clampedH <= 0)
        {
            errorReason = "box width and height must be positive";
            return false;
        }

        annotation.Kind = AnnotationKind.Box;
        annotation.Box = new NormalizedBox
        {
            X = clampedX1,
            Y = clampedY1,
            Width = clampedW,
            Height = clampedH,
        };
        errorReason = null;
        return true;
    }

    private static bool TryBuildPolygonAnnotation(double[] values, Annotation annotation, out string? errorReason)
    {
        var clamped = new List<double>(values.Length);
        foreach (var value in values)
        {
            if (!TryClamp01(value, out var norm))
            {
                errorReason = "polygon coordinates are outside [0, 1]";
                return false;
            }

            clamped.Add(norm);
        }

        if (clamped.Count < 6)
        {
            errorReason = "polygon requires at least 3 points (6 coordinates)";
            return false;
        }

        if (ComputePolygonArea(clamped) < MinPolygonArea)
        {
            errorReason = "polygon has zero or negligible area";
            return false;
        }

        annotation.Kind = AnnotationKind.Polygon;
        annotation.PolygonPoints = clamped;
        errorReason = null;
        return true;
    }

    private static bool TryClamp01(double value, out double clamped)
    {
        if (value < -RoundingEpsilon || value > 1.0 + RoundingEpsilon)
        {
            clamped = 0;
            return false;
        }

        clamped = Math.Clamp(value, 0.0, 1.0);
        return true;
    }

    private static string F(double v)
    {
        var formatted = v.ToString("0.######", CultureInfo.InvariantCulture);
        return string.Equals(formatted, "-0", StringComparison.Ordinal) ? "0" : formatted;
    }
}
