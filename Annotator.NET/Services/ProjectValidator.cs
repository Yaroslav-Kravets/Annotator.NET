// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using Annotator.NET.Models;

public static class ProjectValidator
{
    public static ValidationResult Validate(AnnotationProject project)
    {
        var result = new ValidationResult();
        if (project.Version != FileFormat.SupportedVersion)
        {
            result.AddError($"Unsupported project version {project.Version}.");
        }

        if (project.Classes is null)
        {
            result.AddError("Missing classes array.");
            return result;
        }

        var classIds = new HashSet<int>();
        foreach (var c in project.Classes)
        {
            if (string.IsNullOrWhiteSpace(c.Name))
            {
                result.AddError($"Class id {c.Id} has an empty name.");
            }

            if (!classIds.Add(c.Id))
            {
                result.AddError($"Duplicate class id {c.Id}.");
            }

            if (!IsColorArgb(c.ColorArgb))
            {
                result.AddError($"Class id {c.Id} has invalid colorArgb.");
            }
        }

        if (project.Images is null)
        {
            result.AddError("Missing images array.");
            return result;
        }

        for (var i = 0; i < project.Images.Count; i++)
        {
            var img = project.Images[i];
            var label = string.IsNullOrWhiteSpace(img.FileName) ? $"image[{i}]" : img.FileName;
            if (string.IsNullOrWhiteSpace(img.AbsolutePath))
            {
                result.AddError($"{label}: empty absolutePath.");
                continue;
            }

            if (!File.Exists(img.AbsolutePath))
            {
                result.AddWarning($"{label}: file not found on disk.");
            }

            ValidateAnnotations(img.Annotations, project.Classes, label, result);
        }

        return result;
    }

    private static void ValidateAnnotations(
        List<Annotation> annotations,
        List<LabelClass> classes,
        string imageLabel,
        ValidationResult result)
    {
        var validIds = classes.Select(c => c.Id).ToHashSet();
        for (var a = 0; a < annotations.Count; a++)
        {
            var ann = annotations[a];
            if (!validIds.Contains(ann.ClassId))
            {
                result.AddError($"{imageLabel}, annotation {a}: unknown class id {ann.ClassId}.");
            }

            if (ann.Kind == AnnotationKind.Box)
            {
                if (ann.Box is null)
                {
                    result.AddError($"{imageLabel}, annotation {a}: box is missing.");
                }
                else
                {
                    ValidateBox(ann.Box, $"{imageLabel}, annotation {a}", result);
                }
            }
            else if (ann.Kind == AnnotationKind.Polygon)
            {
                ValidatePolygon(ann.PolygonPoints, $"{imageLabel}, annotation {a}", result);
            }
            else
            {
                result.AddError($"{imageLabel}, annotation {a}: unknown kind.");
            }
        }
    }

    private static void ValidateBox(NormalizedBox box, string ctx, ValidationResult result)
    {
        if (!In01(box.X) || !In01(box.Y) || !In01(box.Width) || !In01(box.Height))
        {
            result.AddError($"{ctx}: box coordinates must be in [0,1].");
        }

        if (box.Width <= 0 || box.Height <= 0)
        {
            result.AddError($"{ctx}: box width and height must be positive.");
        }
    }

    private static void ValidatePolygon(List<double> points, string ctx, ValidationResult result)
    {
        if (points.Count < 6 || points.Count % 2 != 0)
        {
            result.AddError($"{ctx}: polygon needs at least 3 points (6 numbers).");
            return;
        }

        foreach (var p in points)
        {
            if (!In01(p))
            {
                result.AddError($"{ctx}: polygon coordinates must be in [0,1].");
            }
        }
    }

    private static bool In01(double v) => v >= 0 && v <= 1;

    private static bool IsColorArgb(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return false;
        }

        return color.StartsWith('#') && (color.Length == 7 || color.Length == 9);
    }
}
