using Annotator.NET.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Annotator.NET.Views;

public sealed class UserInteractionService : IUserInteractionService
{
    private readonly Window _owner;

    public UserInteractionService(Window owner) => _owner = owner;

    public async Task ShowValidationAsync(string title, ValidationResult result)
    {
        var lines = result.Errors.Concat(result.Warnings.Select(w => $"(warning) {w}")).ToList();
        var body = string.Join(Environment.NewLine, lines);
        var w = new Window
        {
            Title = title,
            Width = 480,
            Height = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer
            {
                Content = new TextBlock { Text = body, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(12) }
            }
        };
        var ok = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
        ok.Click += (_, _) => w.Close();
        var panel = new DockPanel();
        DockPanel.SetDock(ok, Dock.Bottom);
        panel.Children.Add(ok);
        panel.Children.Add((Control)w.Content!);
        w.Content = panel;
        if (_owner.IsVisible)
        {
            await w.ShowDialog(_owner);
        }
        else
        {
            w.Show();
            await Task.Delay(1);
        }
    }

    public async Task<bool> ConfirmAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource<bool>();
        var w = new Window
        {
            Title = title,
            Width = 420,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var stack = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
        stack.Children.Add(new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var yes = new Button { Content = "Yes" };
        var no = new Button { Content = "No" };
        yes.Click += (_, _) => { tcs.SetResult(true); w.Close(); };
        no.Click += (_, _) => { tcs.SetResult(false); w.Close(); };
        buttons.Children.Add(yes);
        buttons.Children.Add(no);
        stack.Children.Add(buttons);
        w.Content = stack;
        w.Closed += (_, _) => tcs.TrySetResult(false);
        await w.ShowDialog(_owner);
        return await tcs.Task;
    }
}
