// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.ViewModels;

using Annotator.NET.Models;
using CommunityToolkit.Mvvm.ComponentModel;

public sealed class ImageRowViewModel : ObservableObject
{
    private bool missing;

    public ImageRowViewModel(ImageItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        this.Item = item;
    }

    public ImageItem Item { get; private set; }

    public string Display => this.Item.FileName;

    public int AnnotationCount => this.Item.Annotations.Count;

    public bool Missing => this.missing;

    public string StatusPrefix => this.Missing ? "!" : string.Empty;

    internal void SetMissing(bool value)
    {
        if (this.SetProperty(ref this.missing, value, nameof(this.Missing)))
        {
            this.OnPropertyChanged(nameof(this.StatusPrefix));
        }
    }

    internal void ReplaceItem(ImageItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        this.Item = item;
        this.OnPropertyChanged(nameof(this.Item));
        this.Refresh();
    }

    public void Refresh()
    {
        this.OnPropertyChanged(nameof(this.Display));
        this.OnPropertyChanged(nameof(this.AnnotationCount));
    }
}
