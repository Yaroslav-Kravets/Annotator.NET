// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using Annotator.NET.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Markdown.Avalonia;

public partial class HelpWindow : Window
{
    public HelpWindow()
        : this(ManualContent.Load())
    {
    }

    public HelpWindow(string manualMarkdown)
    {
        this.InitializeComponent();
        this.Title = $"{AppBranding.DisplayName} — User manual";
        var layout = (DockPanel)this.Content!;
        layout.Children.Insert(0, new MarkdownScrollViewer
        {
            Markdown = manualMarkdown,
            Margin = new Thickness(4, 0),
        });
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => this.Close();
}
