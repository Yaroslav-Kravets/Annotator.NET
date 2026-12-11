// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Services;
using Avalonia.Platform.Storage;
using Xunit;

public class FileDialogServiceTests
{
    [Fact]
    public void Internal_constructor_rejects_null_storage()
    {
        Assert.Throws<ArgumentNullException>(() => new FileDialogService((IStorageProvider)null!));
    }

    [Fact]
    public async Task Save_and_load_dispose_start_folder_and_picked_items()
    {
        var provider = RecordingStorageProvider.Create();
        var dialogs = new FileDialogService(provider.Provider);
        var saved = RecordingStorageItem.CreateFile(new Uri("file:///tmp/saved"));
        provider.SaveFile = saved;

        var savedPath = await dialogs.SaveProjectPathAsync("saved");

        Assert.Equal("/tmp/saved.annotator.json", savedPath);
        Assert.Equal(0, provider.FolderLookupCount);
        Assert.True(RecordingStorageItem.IsDisposed(saved));

        var start = RecordingStorageItem.CreateFolder(new Uri("file:///tmp/"));
        provider.FolderFromPath = start;
        provider.SaveFile = null;
        var cancelled = await dialogs.SaveProjectPathAsync("saved");

        Assert.Null(cancelled);
        Assert.Equal(1, provider.FolderLookupCount);
        Assert.Same(start, provider.SuggestedStartLocation);
        Assert.True(RecordingStorageItem.IsDisposed(start));

        var loadStart = RecordingStorageItem.CreateFolder(new Uri("file:///tmp/"));
        var first = RecordingStorageItem.CreateFile(new Uri("file:///tmp/a.annotator.json"));
        var second = RecordingStorageItem.CreateFile(new Uri("file:///tmp/b.annotator.json"));
        provider.FolderFromPath = loadStart;
        provider.OpenFiles = [first, second];
        var loadedPath = await dialogs.LoadProjectPathAsync("/tmp/current.annotator.json");

        Assert.Equal("/tmp/a.annotator.json", loadedPath);
        Assert.Same(loadStart, provider.SuggestedStartLocation);
        Assert.True(RecordingStorageItem.IsDisposed(loadStart));
        Assert.True(RecordingStorageItem.IsDisposed(first));
        Assert.True(RecordingStorageItem.IsDisposed(second));
    }

    [Fact]
    public async Task Non_local_paths_return_null_and_still_dispose_items()
    {
        var provider = RecordingStorageProvider.Create();
        var dialogs = new FileDialogService(provider.Provider);
        var contentFile = RecordingStorageItem.CreateFile(new Uri("content://app/item"));
        provider.SaveFile = contentFile;

        var saved = await dialogs.SaveProjectPathAsync("proj");

        Assert.Null(saved);
        Assert.True(RecordingStorageItem.IsDisposed(contentFile));

        var loaded = RecordingStorageItem.CreateFile(new Uri("content://app/project"));
        provider.OpenFiles = [loaded];
        var loadedPath = await dialogs.LoadProjectPathAsync();

        Assert.Null(loadedPath);
        Assert.True(RecordingStorageItem.IsDisposed(loaded));
    }

    [Fact]
    public async Task Relative_current_path_skips_folder_lookup_and_still_returns_picked_path()
    {
        var provider = RecordingStorageProvider.Create();
        var dialogs = new FileDialogService(provider.Provider);
        var project = RecordingStorageItem.CreateFile(new Uri("file:///tmp/proj.annotator.json"));
        provider.OpenFiles = [project];

        var loaded = await dialogs.LoadProjectPathAsync("dir/proj.annotator.json");

        Assert.Equal("/tmp/proj.annotator.json", loaded);
        Assert.Equal(0, provider.FolderLookupCount);
        Assert.Null(provider.SuggestedStartLocation);
        Assert.True(RecordingStorageItem.IsDisposed(project));

        var savedFile = RecordingStorageItem.CreateFile(new Uri("file:///tmp/saved.annotator.json"));
        provider.SaveFile = savedFile;
        var saved = await dialogs.SaveProjectPathAsync("proj", "dir/proj.annotator.json");

        Assert.Equal("/tmp/saved.annotator.json", saved);
        Assert.Equal(0, provider.FolderLookupCount);
        Assert.Null(provider.SuggestedStartLocation);
        Assert.Equal(2, provider.PickerCalls);
        Assert.True(RecordingStorageItem.IsDisposed(savedFile));
    }

    [Fact]
    public async Task UriFormatException_from_folder_lookup_falls_back_to_no_start_folder()
    {
        var provider = RecordingStorageProvider.Create();
        provider.ThrowOnFolderLookup = true;
        var dialogs = new FileDialogService(provider.Provider);
        var project = RecordingStorageItem.CreateFile(new Uri("file:///tmp/proj.annotator.json"));
        provider.OpenFiles = [project];

        var loaded = await dialogs.LoadProjectPathAsync("/tmp/proj.annotator.json");

        Assert.Equal("/tmp/proj.annotator.json", loaded);
        Assert.Null(provider.SuggestedStartLocation);
        Assert.True(RecordingStorageItem.IsDisposed(project));

        var savedFile = RecordingStorageItem.CreateFile(new Uri("file:///tmp/out.annotator.json"));
        provider.SaveFile = savedFile;
        var saved = await dialogs.SaveProjectPathAsync("proj", "/tmp/proj.annotator.json");

        Assert.Equal("/tmp/out.annotator.json", saved);
        Assert.Equal(2, provider.FolderLookupCount);
        Assert.Null(provider.SuggestedStartLocation);
        Assert.Equal(2, provider.PickerCalls);
        Assert.True(RecordingStorageItem.IsDisposed(savedFile));
    }

    [Fact]
    public async Task Picker_failure_still_disposes_start_folder()
    {
        var provider = RecordingStorageProvider.Create();
        var start = RecordingStorageItem.CreateFolder(new Uri("file:///tmp/"));
        provider.FolderFromPath = start;
        provider.PickerException = new InvalidOperationException("dialog failed");
        var dialogs = new FileDialogService(provider.Provider);

        await Assert.ThrowsAsync<InvalidOperationException>(() => dialogs.SaveProjectPathAsync("proj", "/tmp/proj.annotator.json"));

        Assert.Equal(1, provider.FolderLookupCount);
        Assert.Same(start, provider.SuggestedStartLocation);
        Assert.True(RecordingStorageItem.IsDisposed(start));
    }

    [Fact]
    public async Task PickImageFiles_skips_non_local_paths_and_disposes_every_item()
    {
        var provider = RecordingStorageProvider.Create();
        var dialogs = new FileDialogService(provider.Provider);
        var remote = RecordingStorageItem.CreateFile(new Uri("content://app/photo"));
        var local = RecordingStorageItem.CreateFile(new Uri("file:///tmp/photo.png"));
        var otherRemote = RecordingStorageItem.CreateFile(new Uri("content://app/other"));
        provider.OpenFiles = [remote, local, otherRemote];

        var paths = await dialogs.PickImageFilesAsync();

        Assert.Equal(["/tmp/photo.png"], paths);
        Assert.True(RecordingStorageItem.IsDisposed(remote));
        Assert.True(RecordingStorageItem.IsDisposed(local));
        Assert.True(RecordingStorageItem.IsDisposed(otherRemote));
    }

    [Fact]
    public async Task Folder_pickers_dispose_every_folder()
    {
        var provider = RecordingStorageProvider.Create();
        var dialogs = new FileDialogService(provider.Provider);
        var images = RecordingStorageItem.CreateFolder(new Uri("file:///tmp/images"));
        var extra = RecordingStorageItem.CreateFolder(new Uri("file:///tmp/other"));
        provider.OpenFolders = [images, extra];

        var folder = await dialogs.PickFolderAsync();

        Assert.Equal("/tmp/images", folder);
        Assert.True(RecordingStorageItem.IsDisposed(images));
        Assert.True(RecordingStorageItem.IsDisposed(extra));

        var export = RecordingStorageItem.CreateFolder(new Uri("content://app/export"));
        var exportExtra = RecordingStorageItem.CreateFolder(new Uri("file:///tmp/export"));
        provider.OpenFolders = [export, exportExtra];
        var exportPath = await dialogs.PickExportFolderAsync();

        Assert.Null(exportPath);
        Assert.True(RecordingStorageItem.IsDisposed(export));
        Assert.True(RecordingStorageItem.IsDisposed(exportExtra));
    }

    [Fact]
    public async Task Class_and_yaml_pickers_dispose_every_item()
    {
        var provider = RecordingStorageProvider.Create();
        var dialogs = new FileDialogService(provider.Provider);
        var classes = RecordingStorageItem.CreateFile(new Uri("file:///tmp/classes"));
        provider.SaveFile = classes;

        var saved = await dialogs.SaveClassesPathAsync("classes");

        Assert.Equal("/tmp/classes.annotator-classes.json", saved);
        Assert.True(RecordingStorageItem.IsDisposed(classes));

        var loaded = RecordingStorageItem.CreateFile(new Uri("file:///tmp/in.annotator-classes.json"));
        var extra = RecordingStorageItem.CreateFile(new Uri("content://app/classes"));
        provider.OpenFiles = [loaded, extra];
        var loadedPath = await dialogs.LoadClassesPathAsync();

        Assert.Equal("/tmp/in.annotator-classes.json", loadedPath);
        Assert.True(RecordingStorageItem.IsDisposed(loaded));
        Assert.True(RecordingStorageItem.IsDisposed(extra));

        var yaml = RecordingStorageItem.CreateFile(new Uri("file:///tmp/data.yaml"));
        var otherYaml = RecordingStorageItem.CreateFile(new Uri("file:///tmp/other.yaml"));
        provider.OpenFiles = [yaml, otherYaml];
        var yamlPath = await dialogs.PickDataYamlAsync();

        Assert.Equal("/tmp/data.yaml", yamlPath);
        Assert.True(RecordingStorageItem.IsDisposed(yaml));
        Assert.True(RecordingStorageItem.IsDisposed(otherYaml));
    }

    [Fact]
    public async Task PickImageFiles_configures_case_insensitive_patterns_and_mime_types()
    {
        var provider = RecordingStorageProvider.Create();
        var dialogs = new FileDialogService(provider.Provider);

        _ = await dialogs.PickImageFilesAsync();

        var filter = Assert.Single(provider.LastOpenOptions?.FileTypeFilter ?? []);
        Assert.Equal("Images", filter.Name);
        Assert.NotNull(filter.Patterns);
        Assert.Equal(
            ["*.jpg", "*.jpeg", "*.png", "*.bmp", "*.JPG", "*.JPEG", "*.PNG", "*.BMP"],
            filter.Patterns);
        Assert.NotNull(filter.MimeTypes);
        Assert.Equal(
            ["image/jpeg", "image/png", "image/bmp"],
            filter.MimeTypes);
    }

    [Fact]
    public async Task PickDataYaml_configures_case_insensitive_patterns_and_mime_types()
    {
        var provider = RecordingStorageProvider.Create();
        var dialogs = new FileDialogService(provider.Provider);

        _ = await dialogs.PickDataYamlAsync();

        var filter = Assert.Single(provider.LastOpenOptions?.FileTypeFilter ?? []);
        Assert.Equal("YAML", filter.Name);
        Assert.NotNull(filter.Patterns);
        Assert.Equal(
            ["*.yaml", "*.yml", "*.YAML", "*.YML"],
            filter.Patterns);
        Assert.NotNull(filter.MimeTypes);
        Assert.Equal(
            ["application/yaml", "application/x-yaml", "text/yaml", "text/x-yaml"],
            filter.MimeTypes);
    }
}
