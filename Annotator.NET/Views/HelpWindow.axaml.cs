using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Annotator.NET.Views;

public partial class HelpWindow : Window
{
    public HelpWindow(string manualMarkdown)
    {
        InitializeComponent();
        ManualText.Text = manualMarkdown;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
