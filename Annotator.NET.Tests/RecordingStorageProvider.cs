// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using System.Reflection;
using Avalonia.Platform.Storage;

public class RecordingStorageProvider : DispatchProxy
{
    public int FolderLookupCount { get; private set; }

    public int PickerCalls { get; private set; }

    public IStorageFolder? SuggestedStartLocation { get; private set; }

    public FilePickerOpenOptions? LastOpenOptions { get; private set; }

    public IStorageFolder? FolderFromPath { get; set; }

    public bool ThrowOnFolderLookup { get; set; }

    public IReadOnlyList<IStorageFile> OpenFiles { get; set; } = [];

    public IStorageFile? SaveFile { get; set; }

    public IReadOnlyList<IStorageFolder> OpenFolders { get; set; } = [];

    public Exception? PickerException { get; set; }

    public IStorageProvider Provider => (IStorageProvider)(object)this;

    public static RecordingStorageProvider Create()
    {
        var proxy = DispatchProxy.Create<IStorageProvider, RecordingStorageProvider>();
        return (RecordingStorageProvider)(object)proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        return targetMethod.Name switch
        {
            nameof(IStorageProvider.OpenFilePickerAsync) => this.OpenFilePicker(args),
            nameof(IStorageProvider.SaveFilePickerAsync) => this.SaveFilePicker(args),
            nameof(IStorageProvider.OpenFolderPickerAsync) => this.OpenFolderPicker(args),
            nameof(IStorageProvider.TryGetFolderFromPathAsync) => this.TryGetFolder(),
            _ => throw new NotSupportedException(targetMethod.Name),
        };
    }

    private Task<IReadOnlyList<IStorageFile>> OpenFilePicker(object?[]? args)
    {
        this.PickerCalls++;
        this.LastOpenOptions = args is { Length: > 0 } ? args[0] as FilePickerOpenOptions : null;
        this.RememberStart(args);
        if (this.PickerException is not null)
        {
            return Task.FromException<IReadOnlyList<IStorageFile>>(this.PickerException);
        }

        return Task.FromResult(this.OpenFiles);
    }

    private Task<IStorageFile?> SaveFilePicker(object?[]? args)
    {
        this.PickerCalls++;
        this.RememberStart(args);
        if (this.PickerException is not null)
        {
            return Task.FromException<IStorageFile?>(this.PickerException);
        }

        return Task.FromResult(this.SaveFile);
    }

    private Task<IReadOnlyList<IStorageFolder>> OpenFolderPicker(object?[]? args)
    {
        this.PickerCalls++;
        this.RememberStart(args);
        if (this.PickerException is not null)
        {
            return Task.FromException<IReadOnlyList<IStorageFolder>>(this.PickerException);
        }

        return Task.FromResult(this.OpenFolders);
    }

    private Task<IStorageFolder?> TryGetFolder()
    {
        this.FolderLookupCount++;
        if (this.ThrowOnFolderLookup)
        {
            throw new UriFormatException("invalid folder");
        }

        return Task.FromResult(this.FolderFromPath);
    }

    private void RememberStart(object?[]? args)
    {
        if (args is not { Length: > 0 })
        {
            return;
        }

        this.SuggestedStartLocation = args[0] switch
        {
            FilePickerOpenOptions open => open.SuggestedStartLocation,
            FilePickerSaveOptions save => save.SuggestedStartLocation,
            FolderPickerOpenOptions folder => folder.SuggestedStartLocation,
            _ => null,
        };
    }
}
