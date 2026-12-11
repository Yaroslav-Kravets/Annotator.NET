// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.IO.Abstractions;
using Annotator.NET.Models;

public static class ProjectValidator
{
    private const double BoundsEpsilon = 1e-9;

    public static ValidationResult Validate(
        IFileSystem fileSystem,
        AnnotationProject project,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(project);

        cancellationToken.ThrowIfCancellationRequested();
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

        if (project.Classes.Count == 0)
        {
            result.AddError("Project must contain at least one class.");
            return result;
        }

        var classIds = ClassListValidator.ValidateClasses(project.Classes, result);

        if (project.Images is null)
        {
            result.AddError("Missing images array.");
            return result;
        }

        var firstImageIndexByPath = new Dictionary<string, int>(project.Images.Count, PathComparer);
        var projectAnnotationIds = new HashSet<Guid>();

        for (var i = 0; i < project.Images.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new OperationProgress(
                i + 1,
                project.Images.Count,
                $"Validating images ({i + 1} / {project.Images.Count})..."));

            var img = project.Images[i];
            if (img is null)
            {
                result.AddError($"image[{i}] is null.");
                continue;
            }

            var label = string.IsNullOrWhiteSpace(img.FileName) ? $"image[{i}]" : img.FileName;
            if (string.IsNullOrWhiteSpace(img.AbsolutePath))
            {
                result.AddError($"{label}: empty absolutePath.");
                continue;
            }

            if (firstImageIndexByPath.TryGetValue(img.AbsolutePath, out var firstIndex))
            {
                result.AddError($"{label}: duplicate absolutePath (already used by image[{firstIndex}]).");
            }
            else
            {
                firstImageIndexByPath.Add(img.AbsolutePath, i);
            }

            if (!fileSystem.File.Exists(img.AbsolutePath))
            {
                result.AddWarning($"{label}: file not found on disk.");
            }

            if (img.Annotations is null)
            {
                result.AddError($"{label}: missing annotations array.");
                continue;
            }

            ValidateAnnotations(img.Annotations, classIds, label, projectAnnotationIds, result);
        }

        return result;
    }

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static void ValidateAnnotations(
        List<Annotation> annotations,
        IReadOnlySet<int> validIds,
        string imageLabel,
        HashSet<Guid> projectAnnotationIds,
        ValidationResult result)
    {
        ArgumentNullException.ThrowIfNull(projectAnnotationIds);

        for (var a = 0; a < annotations.Count; a++)
        {
            var ann = annotations[a];
            if (ann is null)
            {
                result.AddError($"{imageLabel}, annotation {a}: entry is null.");
                continue;
            }

            if (ann.Id == Guid.Empty)
            {
                result.AddError($"{imageLabel}, annotation {a}: missing or empty annotation id.");
            }
            else if (!projectAnnotationIds.Add(ann.Id))
            {
                result.AddError($"{imageLabel}, annotation {a}: duplicate annotation id {ann.Id}.");
            }

            if (!validIds.Contains(ann.ClassId))
            {
                result.AddError($"{imageLabel}, annotation {a}: unknown class id {ann.ClassId}.");
            }

            if (ann.PolygonPoints is null)
            {
                result.AddError($"{imageLabel}, annotation {a}: missing polygonPoints array.");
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
                if (ann.PolygonPoints is not null)
                {
                    ValidatePolygon(ann.PolygonPoints, $"{imageLabel}, annotation {a}", result);
                }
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
        else if (box.X + box.Width > 1.0 + BoundsEpsilon || box.Y + box.Height > 1.0 + BoundsEpsilon)
        {
            result.AddError($"{ctx}: box extends outside [0,1] bounds.");
        }

        if (box.Width <= 0 || box.Height <= 0)
        {
            result.AddError($"{ctx}: box width and height must be positive.");
        }
    }

    private static void ValidatePolygon(List<double>? points, string ctx, ValidationResult result)
    {
        if (points is null || points.Count < 6 || points.Count % 2 != 0)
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

        if (YoloFormat.ComputePolygonArea(points) < YoloFormat.MinPolygonArea)
        {
            result.AddError($"{ctx}: polygon area must be positive.");
        }
    }

    private static bool In01(double v) => v >= 0 && v <= 1;
}
