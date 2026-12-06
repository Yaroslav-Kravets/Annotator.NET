// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Serialization;
using Annotator.NET.Models;

public static class ProjectStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void Save(
        IFileSystem fileSystem,
        AnnotationProject project,
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(path);

        cancellationToken.ThrowIfCancellationRequested();
        FileFormat.EnsureExtension(path, FileFormat.ProjectExtension);
        var json = JsonSerializer.Serialize(project, Options);
        cancellationToken.ThrowIfCancellationRequested();
        AtomicFileWriter.WriteAllTextAtomic(fileSystem, path, json, cancellationToken);
    }

    public static (AnnotationProject Project, ValidationResult Validation) Load(
        IFileSystem fileSystem,
        string path,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(path);

        cancellationToken.ThrowIfCancellationRequested();
        FileFormat.EnsureExtension(path, FileFormat.ProjectExtension);
        AnnotationProject project;
        try
        {
            var text = fileSystem.File.ReadAllText(path);
            cancellationToken.ThrowIfCancellationRequested();
            var deserialized = JsonSerializer.Deserialize<AnnotationProject>(text, Options);
            if (deserialized is null)
            {
                var vr = new ValidationResult();
                vr.AddError("Project file is null or empty.");
                throw new ProjectValidationException(vr);
            }

            project = deserialized;
        }
        catch (JsonException ex)
        {
            var vr = new ValidationResult();
            vr.AddError($"Invalid JSON: {ex.Message}");
            throw new ProjectValidationException(vr);
        }

        var validation = ProjectValidator.Validate(fileSystem, project, progress, cancellationToken);
        if (!validation.IsValid)
        {
            throw new ProjectValidationException(validation);
        }

        return (project, validation);
    }

    public static AnnotationProject Clone(AnnotationProject project)
    {
        ArgumentNullException.ThrowIfNull(project);

        var clone = new AnnotationProject
        {
            Version = project.Version,
            Classes = new List<LabelClass>(project.Classes.Count),
            Images = new List<ImageItem>(project.Images.Count),
        };

        foreach (var cls in project.Classes)
        {
            clone.Classes.Add(new LabelClass
            {
                Id = cls.Id,
                Name = cls.Name,
                ColorArgb = cls.ColorArgb,
            });
        }

        foreach (var image in project.Images)
        {
            var clonedImage = new ImageItem
            {
                AbsolutePath = image.AbsolutePath,
                Annotations = new List<Annotation>(image.Annotations.Count),
            };
            foreach (var ann in image.Annotations)
            {
                clonedImage.Annotations.Add(new Annotation
                {
                    Id = ann.Id,
                    ClassId = ann.ClassId,
                    Kind = ann.Kind,
                    Box = ann.Box is null
                        ? null
                        : new NormalizedBox
                        {
                            X = ann.Box.X,
                            Y = ann.Box.Y,
                            Width = ann.Box.Width,
                            Height = ann.Box.Height,
                        },
                    PolygonPoints = new List<double>(ann.PolygonPoints),
                });
            }

            clone.Images.Add(clonedImage);
        }

        return clone;
    }

    public static bool ContentEquals(AnnotationProject left, AnnotationProject right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        if (ReferenceEquals(left, right))
        {
            return true;
        }

        return left.Version == right.Version
            && ClassesEqual(left.Classes, right.Classes)
            && ImagesEqual(left.Images, right.Images);
    }

    internal static bool AnnotationsEqual(Annotation? left, Annotation? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null)
        {
            return false;
        }

        return left.Id == right.Id
            && left.ClassId == right.ClassId
            && left.Kind == right.Kind
            && BoxesEqual(left.Box, right.Box)
            && PolygonPointsEqual(left.PolygonPoints, right.PolygonPoints);
    }

    internal static bool BoxesEqual(NormalizedBox? left, NormalizedBox? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null)
        {
            return false;
        }

        return left.X.Equals(right.X)
            && left.Y.Equals(right.Y)
            && left.Width.Equals(right.Width)
            && left.Height.Equals(right.Height);
    }

    internal static bool LabelsEqual(LabelClass? left, LabelClass? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null)
        {
            return false;
        }

        return left.Id == right.Id
            && string.Equals(left.Name, right.Name, StringComparison.Ordinal)
            && string.Equals(left.ColorArgb, right.ColorArgb, StringComparison.Ordinal);
    }

    private static bool ClassesEqual(IReadOnlyList<LabelClass>? left, IReadOnlyList<LabelClass>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!LabelsEqual(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ImagesEqual(IReadOnlyList<ImageItem>? left, IReadOnlyList<ImageItem>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!ImageItemsEqual(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ImageItemsEqual(ImageItem? left, ImageItem? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null)
        {
            return false;
        }

        if (!string.Equals(left.AbsolutePath, right.AbsolutePath, StringComparison.Ordinal))
        {
            return false;
        }

        var leftAnns = left.Annotations;
        var rightAnns = right.Annotations;
        if (ReferenceEquals(leftAnns, rightAnns))
        {
            return true;
        }

        if (leftAnns is null || rightAnns is null || leftAnns.Count != rightAnns.Count)
        {
            return false;
        }

        for (var i = 0; i < leftAnns.Count; i++)
        {
            if (!AnnotationsEqual(leftAnns[i], rightAnns[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool PolygonPointsEqual(IReadOnlyList<double>? left, IReadOnlyList<double>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!left[i].Equals(right[i]))
            {
                return false;
            }
        }

        return true;
    }
}
