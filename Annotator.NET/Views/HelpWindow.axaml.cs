using Annotator.NET.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Markdown.Avalonia;

namespace Annotator.NET.Views;

public partial class HelpWindow : Window
{
    public HelpWindow() : this(ManualContent.Load())
    {
    }

    public HelpWindow(string manualMarkdown)
    {
        InitializeComponent();
        var layout = (DockPanel)Content!;
        layout.Children.Insert(0, new MarkdownScrollViewer
        {
            Markdown = manualMarkdown,
            Margin = new Thickness(4, 0),
        });
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}