// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.FileSystem.TestSupport;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Annotator.NET.ViewModels;
using Annotator.NET.Views;
using Avalonia.Controls;
using Xunit;

public class ValidationTests
{
    [Fact]
    public void ProjectValidator_rejects_unknown_class_on_annotation()
    {
        var p = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "a", ColorArgb = "#FF000000" }],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = "x.png",
                    Annotations =
                    [
                        new Annotation
                        {
                            ClassId = 9,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox
                            {
                                X = 0.1,
                                Y = 0.1,
                                Width = 0.2,
                                Height = 0.2,
                            },
                        },
                    ],
                },
            ],
        };
        var vr = ProjectValidator.Validate(InMemoryFileSystem.Create(), p);
        Assert.False(vr.IsValid);
    }

    [Fact]
    public void ClassStore_round_trip()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "labels.annotator-classes.json");
        ClassStore.Save(scope.FileSystem, [new LabelClass { Id = 0, Name = "bee", ColorArgb = "#FF4FC3F7" }], path);
        var (file, vr) = ClassStore.Load(scope.FileSystem, path);
        Assert.True(vr.IsValid);
        Assert.Single(file.Classes);
        Assert.Equal("bee", file.Classes[0].Name);
    }

    [Fact]
    public void ProjectStore_rejects_wrong_extension()
    {
        var ex = Assert.Throws<ProjectValidationException>(() => ProjectStore.Load(InMemoryFileSystem.Create(), "/tmp/foo.json"));
        Assert.Contains("annotator.json", ex.Message);
    }

    [Fact]
    public void ProjectStore_load_rejects_null_root()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "null-root.annotator.json");
        scope.FileSystem.File.WriteAllText(path, "null");

        var ex = Assert.Throws<ProjectValidationException>(() => ProjectStore.Load(scope.FileSystem, path));

        Assert.Contains(ex.Result.Errors, e => e.Contains("null or empty", StringComparison.Ordinal));
    }

    [Fact]
    public void ClassStore_load_rejects_null_root()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "null-root.annotator-classes.json");
        scope.FileSystem.File.WriteAllText(path, "null");

        var ex = Assert.Throws<ProjectValidationException>(() => ClassStore.Load(scope.FileSystem, path));

        Assert.Contains(ex.Result.Errors, e => e.Contains("null or empty", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"foo\":\"bar\"}")]
    public void ProjectStore_load_rejects_missing_required_top_level_properties(string json)
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "invalid-shape.annotator.json");
        scope.FileSystem.File.WriteAllText(path, json);

        var ex = Assert.Throws<ProjectValidationException>(() => ProjectStore.Load(scope.FileSystem, path));

        Assert.Contains(ex.Result.Errors, e => e.Contains("Invalid JSON", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectStore_load_rejects_empty_classes_array()
    {
        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "empty-classes.annotator.json");
        const string json = """
            {
              "version": 1,
              "classes": [],
              "images": []
            }
            """;
        scope.FileSystem.File.WriteAllText(path, json);

        var ex = Assert.Throws<ProjectValidationException>(() => ProjectStore.Load(scope.FileSystem, path));

        Assert.Contains(ex.Result.Errors, e => e.Contains("at least one class", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectValidator_rejects_empty_classes_list()
    {
        var project = new AnnotationProject
        {
            Classes = [],
            Images = [],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("at least one class", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectStore_load_rejects_annotation_without_id()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "box.png");
        fs.File.WriteAllBytes(imagePath, [1, 2, 3]);
        var projectPath = InMemoryFileSystem.PreparePath(fs, "missing-id.annotator.json");
        var escapedImagePath = imagePath.Replace("\\", "\\\\", StringComparison.Ordinal);
        var json = $$"""
            {
              "version": 1,
              "classes": [{ "id": 0, "name": "cat", "colorArgb": "#FF4FC3F7" }],
              "images": [
                {
                  "absolutePath": "{{escapedImagePath}}",
                  "annotations": [
                    {
                      "classId": 0,
                      "kind": 0,
                      "box": { "x": 0.1, "y": 0.2, "width": 0.3, "height": 0.4 },
                      "polygonPoints": []
                    }
                  ]
                }
              ]
            }
            """;
        fs.File.WriteAllText(projectPath, json);

        var ex = Assert.Throws<ProjectValidationException>(() => ProjectStore.Load(fs, projectPath));

        Assert.Contains(ex.Result.Errors, e => e.Contains("Invalid JSON", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectValidator_uses_injected_filesystem_for_image_existence_warning()
    {
        using var scope = new TestFileSystemScope();
        var existingPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "imgs", "present.png");
        scope.FileSystem.File.WriteAllBytes(existingPath, [1, 2, 3]);
        var missingPath = InMemoryFileSystem.UnderRoot(scope.FileSystem, "imgs", "missing.png");

        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images =
            [
                new ImageItem { AbsolutePath = existingPath },
                new ImageItem { AbsolutePath = missingPath },
            ],
        };

        var result = ProjectValidator.Validate(scope.FileSystem, project);

        Assert.True(result.IsValid);
        Assert.Single(result.Warnings);
        Assert.Contains("missing.png", result.Warnings[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectStore_load_rejects_null_arrays_and_null_elements_without_throwing()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;

        var nullElementsPath = InMemoryFileSystem.PreparePath(fs, "null-elements.annotator.json");
        var nullElementsJson = """
            {
              "version": 1,
              "classes": [null, { "id": 0, "name": "cat", "colorArgb": "#FF4FC3F7" }],
              "images": [null, { "absolutePath": "/data/a.png", "annotations": [null] }]
            }
            """;
        fs.File.WriteAllText(nullElementsPath, nullElementsJson);

        var ex1 = Assert.Throws<ProjectValidationException>(() => ProjectStore.Load(fs, nullElementsPath));
        Assert.NotEmpty(ex1.Result.Errors);

        var nullPropsPath = InMemoryFileSystem.PreparePath(fs, "null-props.annotator.json");
        var nullPropsJson = """
            {
              "version": 1,
              "classes": [{ "id": 0, "name": "cat", "colorArgb": "#FF4FC3F7" }],
              "images": [
                { "absolutePath": "/data/a.png", "annotations": null },
                {
                  "absolutePath": "/data/b.png",
                  "annotations": [{
                    "id": "22222222-2222-2222-2222-222222222222",
                    "classId": 0,
                    "kind": 1,
                    "polygonPoints": null
                  }]
                }
              ]
            }
            """;
        fs.File.WriteAllText(nullPropsPath, nullPropsJson);

        var ex2 = Assert.Throws<ProjectValidationException>(() => ProjectStore.Load(fs, nullPropsPath));
        Assert.True(ex2.Result.Errors.Count >= 2);
    }

    [Fact]
    public void ProjectValidator_rejects_negative_class_id_and_null_project()
    {
        Assert.Throws<ArgumentNullException>(() => ProjectValidator.Validate(null!, new AnnotationProject()));
        Assert.Throws<ArgumentNullException>(() => ProjectValidator.Validate(InMemoryFileSystem.Create(), null!));

        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = -1, Name = "bad", ColorArgb = "#FF4FC3F7" }],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("-1", StringComparison.Ordinal));
    }

    [Fact]
    public void ClassListValidator_rejects_null_file_and_null_class_entries()
    {
        Assert.Throws<ArgumentNullException>(() => ClassListValidator.Validate(null!));

        using var scope = new TestFileSystemScope();
        var path = InMemoryFileSystem.PreparePath(scope.FileSystem, "null-class.annotator-classes.json");
        var json = """
            {
              "version": 1,
              "classes": [null, { "id": 0, "name": "cat", "colorArgb": "#FF4FC3F7" }]
            }
            """;
        scope.FileSystem.File.WriteAllText(path, json);

        var ex = Assert.Throws<ProjectValidationException>(() => ClassStore.Load(scope.FileSystem, path));
        Assert.NotEmpty(ex.Result.Errors);
    }

    [Theory]
    [InlineData("#")]
    [InlineData("#FFF")]
    [InlineData("#GGGGGG")]
    [InlineData("red")]
    public void ClassListValidator_rejects_invalid_color_formats(string badColor)
    {
        var file = new ClassListFile
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = badColor }],
        };

        var result = ClassListValidator.Validate(file);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("colorArgb", StringComparison.Ordinal));
    }

    [Fact]
    public void ClassListValidator_rejects_negative_class_id_and_accepts_valid_hex_colors()
    {
        var bad = new ClassListFile
        {
            Classes = [new LabelClass { Id = -1, Name = "cat", ColorArgb = "#FF4FC3F7" }],
        };
        Assert.False(ClassListValidator.Validate(bad).IsValid);

        var good = new ClassListFile
        {
            Classes =
            [
                new LabelClass { Id = 0, Name = "cat", ColorArgb = "#112233" },
                new LabelClass { Id = 1, Name = "dog", ColorArgb = "#ff4fc3f7" },
            ],
        };
        Assert.True(ClassListValidator.Validate(good).IsValid);
    }

    [Fact]
    public void ProjectValidator_rejects_zero_area_polygon()
    {
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = "x.png",
                    Annotations =
                    [
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Polygon,
                            PolygonPoints = [0.2, 0.5, 0.5, 0.5, 0.8, 0.5],
                        },
                    ],
                },
            ],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("polygon area must be positive", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0.8, 0.1, 0.3, 0.2)]
    [InlineData(0.1, 0.7, 0.2, 0.4)]
    public void ProjectValidator_rejects_box_overflowing_right_or_bottom_bounds(
        double x,
        double y,
        double width,
        double height)
    {
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = "x.png",
                    Annotations =
                    [
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox { X = x, Y = y, Width = width, Height = height },
                        },
                    ],
                },
            ],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("bounds", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectValidator_accepts_box_touching_right_bottom_edge()
    {
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = "x.png",
                    Annotations =
                    [
                        new Annotation
                        {
                            ClassId = 0,
                            Kind = AnnotationKind.Box,
                            Box = new NormalizedBox
                            {
                                X = 0.25,
                                Y = 0.5,
                                Width = 0.75 + 1e-15,
                                Height = 0.5,
                            },
                        },
                    ],
                },
            ],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("#GGGGGG")]
    [InlineData("#FFF")]
    public void ProjectValidator_rejects_invalid_hex_color_formats(string badColor)
    {
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = badColor }],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("colorArgb", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectStore_save_omits_redundant_fileName_and_load_computes_it()
    {
        using var scope = new TestFileSystemScope();
        var imagePath = InMemoryFileSystem.PreparePath(scope.FileSystem, "photo.png");
        scope.FileSystem.File.WriteAllBytes(imagePath, [1, 2, 3]);
        var projectPath = InMemoryFileSystem.PreparePath(scope.FileSystem, "sample.annotator.json");
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images = [new ImageItem { AbsolutePath = imagePath }],
        };

        ProjectStore.Save(scope.FileSystem, project, projectPath);
        var json = scope.FileSystem.File.ReadAllText(projectPath);

        Assert.DoesNotContain("\"fileName\"", json, StringComparison.Ordinal);

        var (loaded, validation) = ProjectStore.Load(scope.FileSystem, projectPath);
        Assert.True(validation.IsValid);
        Assert.Equal("photo.png", loaded.Images[0].FileName);
    }

    [Fact]
    public void ProjectStore_load_rejects_null_polygonPoints_on_box_annotation()
    {
        using var scope = new TestFileSystemScope();
        var fs = scope.FileSystem;
        var imagePath = InMemoryFileSystem.PreparePath(fs, "imgs", "box.png");
        fs.File.WriteAllBytes(imagePath, [1, 2, 3]);
        var projectPath = InMemoryFileSystem.PreparePath(fs, "box-null-poly.annotator.json");
        var escapedImagePath = imagePath.Replace("\\", "\\\\", StringComparison.Ordinal);
        var json = $$"""
            {
              "version": 1,
              "classes": [{ "id": 0, "name": "cat", "colorArgb": "#FF4FC3F7" }],
              "images": [
                {
                  "absolutePath": "{{escapedImagePath}}",
                  "annotations": [
                    {
                      "id": "11111111-1111-1111-1111-111111111111",
                      "classId": 0,
                      "kind": 0,
                      "box": { "x": 0.1, "y": 0.2, "width": 0.3, "height": 0.4 },
                      "polygonPoints": null
                    }
                  ]
                }
              ]
            }
            """;
        fs.File.WriteAllText(projectPath, json);

        var ex = Assert.Throws<ProjectValidationException>(() => ProjectStore.Load(fs, projectPath));
        Assert.Contains(ex.Result.Errors, e => e.Contains("missing polygonPoints array", StringComparison.Ordinal));
    }

    [Fact]
    public void Public_service_entry_points_validate_null_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => new ProjectValidationException(null!));
        Assert.Throws<ArgumentNullException>(() => new FileDialogService((TopLevel)null!));
        Assert.Throws<ArgumentNullException>(() => new AnnotationClassChangedEventArgs(null!, 0));
        Assert.Throws<ArgumentNullException>(() => new ImageRowViewModel(null!));
        Assert.Throws<ArgumentNullException>(() => FileFormat.EnsureExtension(null!, FileFormat.ProjectExtension));
        Assert.Throws<ArgumentException>(() => FileFormat.EnsureExtension("a.annotator.json", " "));
        Assert.Throws<ArgumentNullException>(() => FileFormat.AppendExtensionIfMissing(null!, FileFormat.ProjectExtension));
        Assert.Throws<ArgumentException>(() => FileFormat.AppendExtensionIfMissing("myproject", " "));
        Assert.Throws<ArgumentNullException>(() => ClassStore.Save(null!, [], "a.annotator-classes.json"));
        Assert.Throws<ArgumentNullException>(() => ClassStore.Save(InMemoryFileSystem.Create(), null!, "a.annotator-classes.json"));
        Assert.Throws<ArgumentNullException>(() => ClassStore.Save(InMemoryFileSystem.Create(), [], null!));
        Assert.Throws<ArgumentNullException>(() => ClassStore.Load(null!, "a.annotator-classes.json"));
        Assert.Throws<ArgumentNullException>(() => ProjectStore.Save(null!, new AnnotationProject(), "a.annotator.json"));
        Assert.Throws<ArgumentNullException>(() => ProjectStore.Save(InMemoryFileSystem.Create(), null!, "a.annotator.json"));
        Assert.Throws<ArgumentNullException>(() => ProjectStore.Save(InMemoryFileSystem.Create(), new AnnotationProject(), null!));
        Assert.Throws<ArgumentNullException>(() => ProjectStore.Load(null!, "a.annotator.json"));

        using var vm = new MainViewModel(InMemoryFileSystem.Create());
        Assert.Throws<ArgumentNullException>(() => vm.CommitAnnotation(null!));
        Assert.Throws<ArgumentNullException>(() => vm.ChangeAnnotationClass(null!, 0));
    }

    [Fact]
    public void ProjectValidator_rejects_duplicate_image_absolutePath()
    {
        var path = "/data/same.png";
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images =
            [
                new ImageItem { AbsolutePath = path },
                new ImageItem { AbsolutePath = path },
            ],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("duplicate absolutePath", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectValidator_rejects_duplicate_annotation_id_on_same_image()
    {
        var id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = "a.png",
                    Annotations =
                    [
                        CreateBoxAnnotation(id),
                        CreateBoxAnnotation(id),
                    ],
                },
            ],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("duplicate annotation id", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectValidator_rejects_duplicate_annotation_id_across_images()
    {
        var id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = "a.png",
                    Annotations = [CreateBoxAnnotation(id)],
                },
                new ImageItem
                {
                    AbsolutePath = "b.png",
                    Annotations = [CreateBoxAnnotation(id)],
                },
            ],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("duplicate annotation id", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectValidator_rejects_empty_annotation_id()
    {
        var project = new AnnotationProject
        {
            Classes = [new LabelClass { Id = 0, Name = "cat", ColorArgb = "#FF4FC3F7" }],
            Images =
            [
                new ImageItem
                {
                    AbsolutePath = "a.png",
                    Annotations = [CreateBoxAnnotation(Guid.Empty)],
                },
            ],
        };

        var result = ProjectValidator.Validate(InMemoryFileSystem.Create(), project);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("empty annotation id", StringComparison.Ordinal));
    }

    private static Annotation CreateBoxAnnotation(Guid id) =>
        new()
        {
            Id = id,
            ClassId = 0,
            Kind = AnnotationKind.Box,
            Box = new NormalizedBox { X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 },
        };

    [Fact]
    public void ManualContent_loads_embedded_manual_without_contradictory_import_note()
    {
        var manual = ManualContent.Load();

        Assert.Contains("YOLO Image Annotator.NET user manual", manual, StringComparison.Ordinal);
        Assert.DoesNotContain("Replace is blocked", manual, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/tmp/myproject", ".annotator.json", "/tmp/myproject.annotator.json")]
    [InlineData("/tmp/myproject.json", ".annotator.json", "/tmp/myproject.json.annotator.json")]
    [InlineData("/tmp/myproject.annotator.json", ".annotator.json", "/tmp/myproject.annotator.json")]
    [InlineData("/tmp/myproject.ANNOTATOR.JSON", ".annotator.json", "/tmp/myproject.ANNOTATOR.JSON")]
    [InlineData("/tmp/classes", ".annotator-classes.json", "/tmp/classes.annotator-classes.json")]
    [InlineData("/tmp/classes.annotator-classes.json", ".annotator-classes.json", "/tmp/classes.annotator-classes.json")]
    public void FileFormat_AppendExtensionIfMissing_appends_only_when_missing(
        string input,
        string extension,
        string expected)
    {
        var actual = FileFormat.AppendExtensionIfMissing(input, extension);

        Assert.Equal(expected, actual);
        FileFormat.EnsureExtension(actual, extension);
    }
}
