// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.Text.Json;
using System.Text.Json.Serialization;
using Annotator.NET.Models;

public static class ClassStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void Save(IReadOnlyList<LabelClass> classes, string path)
    {
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(path);

        FileFormat.EnsureExtension(path, FileFormat.ClassesExtension);
        var file = new ClassListFile { Classes = classes.ToList() };
        AppIo.FileSystem.File.WriteAllText(path, JsonSerializer.Serialize(file, Options));
    }

    public static (ClassListFile File, ValidationResult Validation) Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        FileFormat.EnsureExtension(path, FileFormat.ClassesExtension);
        ClassListFile file;
        try
        {
            file = JsonSerializer.Deserialize<ClassListFile>(AppIo.FileSystem.File.ReadAllText(path), Options)
                   ?? new ClassListFile();
        }
        catch (JsonException ex)
        {
            var vr = new ValidationResult();
            vr.AddError($"Invalid JSON: {ex.Message}");
            throw new ProjectValidationException(vr);
        }

        var validation = ClassListValidator.Validate(file);
        if (!validation.IsValid)
        {
            throw new ProjectValidationException(validation);
        }

        return (file, validation);
    }
}
