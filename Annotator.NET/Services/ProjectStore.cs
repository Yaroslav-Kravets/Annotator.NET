// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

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
        AnnotationProject project,
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(path);

        cancellationToken.ThrowIfCancellationRequested();
        FileFormat.EnsureExtension(path, FileFormat.ProjectExtension);
        var json = JsonSerializer.Serialize(project, Options);
        cancellationToken.ThrowIfCancellationRequested();
        AppIo.FileSystem.File.WriteAllText(path, json);
    }

    public static (AnnotationProject Project, ValidationResult Validation) Load(
        string path,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);

        cancellationToken.ThrowIfCancellationRequested();
        FileFormat.EnsureExtension(path, FileFormat.ProjectExtension);
        AnnotationProject project;
        try
        {
            var text = AppIo.FileSystem.File.ReadAllText(path);
            cancellationToken.ThrowIfCancellationRequested();
            project = JsonSerializer.Deserialize<AnnotationProject>(text, Options)
                      ?? new AnnotationProject();
        }
        catch (JsonException ex)
        {
            var vr = new ValidationResult();
            vr.AddError($"Invalid JSON: {ex.Message}");
            throw new ProjectValidationException(vr);
        }

        var validation = ProjectValidator.Validate(project, progress, cancellationToken);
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
        return JsonSerializer.Serialize(left, Options) == JsonSerializer.Serialize(right, Options);
    }
}
