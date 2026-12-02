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

    public static void Save(AnnotationProject project, string path)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(path);

        FileFormat.EnsureExtension(path, FileFormat.ProjectExtension);
        var json = JsonSerializer.Serialize(project, Options);
        AppIo.FileSystem.File.WriteAllText(path, json);
    }

    public static (AnnotationProject Project, ValidationResult Validation) Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        FileFormat.EnsureExtension(path, FileFormat.ProjectExtension);
        AnnotationProject project;
        try
        {
            project = JsonSerializer.Deserialize<AnnotationProject>(AppIo.FileSystem.File.ReadAllText(path), Options)
                      ?? new AnnotationProject();
        }
        catch (JsonException ex)
        {
            var vr = new ValidationResult();
            vr.AddError($"Invalid JSON: {ex.Message}");
            throw new ProjectValidationException(vr);
        }

        var validation = ProjectValidator.Validate(project);
        if (!validation.IsValid)
        {
            throw new ProjectValidationException(validation);
        }

        return (project, validation);
    }

    public static AnnotationProject Clone(AnnotationProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return JsonSerializer.Deserialize<AnnotationProject>(JsonSerializer.Serialize(project, Options), Options)
            ?? new AnnotationProject();
    }

    public static bool ContentEquals(AnnotationProject left, AnnotationProject right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return JsonSerializer.Serialize(left, Options) == JsonSerializer.Serialize(right, Options);
    }
}
