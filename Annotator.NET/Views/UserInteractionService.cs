// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using Annotator.NET.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

public sealed class UserInteractionService : IUserInteractionService
{
    private const double DialogWidth = 380;
    private const double MessageMaxWidth = 300;
    private static readonly IBrush WarningFill = new SolidColorBrush(Color.Parse("#E6A817"));

    private readonly Window owner;

    public UserInteractionService(Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        this.owner = owner;
    }

    public async Task ShowValidationAsync(string title, ValidationResult result)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(result);

        var lines = result.Errors.Concat(result.Warnings.Select(w => $"(warning) {w}")).ToList();
        var body = string.Join(Environment.NewLine, lines);
        await this.ShowAcknowledgmentAsync(title, body, lines.Count > 4, scrollMaxHeight: 160);
    }

    public Task<bool> ConfirmAsync(string title, string message)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        return this.ShowYesNoAsync(title, message);
    }

    private async Task ShowAcknowledgmentAsync(string title, string message, bool scroll, double scrollMaxHeight)
    {
        var w = CreateDialogWindow(title);
        var stack = CreateMessageStack(message, scroll, scrollMaxHeight);
        var ok = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => w.Close();
        stack.Children.Add(ok);
        w.Content = stack;
        await w.ShowDialog(this.owner);
    }

    private async Task<bool> ShowYesNoAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource<bool>();
        var w = CreateDialogWindow(title);
        var stack = CreateMessageStack(message, scroll: false, scrollMaxHeight: 0);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var yes = new Button { Content = "Yes" };
        var no = new Button { Content = "No", IsCancel = true };
        yes.Click += (_, _) =>
        {
            tcs.TrySetResult(true);
            w.Close();
        };
        no.Click += (_, _) =>
        {
            tcs.TrySetResult(false);
            w.Close();
        };
        w.Closed += (_, _) => tcs.TrySetResult(false);
        buttons.Children.Add(yes);
        buttons.Children.Add(no);
        stack.Children.Add(buttons);
        w.Content = stack;
        await w.ShowDialog(this.owner);
        return await tcs.Task;
    }

    private static Window CreateDialogWindow(string title)
        => new()
        {
            Title = title,
            Width = DialogWidth,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
        };

    private static StackPanel CreateMessageStack(string message, bool scroll, double scrollMaxHeight)
    {
        var text = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = MessageMaxWidth,
        };
        var messageBody = scroll
            ? new ScrollViewer { Content = text, MaxHeight = scrollMaxHeight }
            : (Control)text;

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
        };
        var icon = CreateWarningIcon();
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(messageBody, 1);
        row.Children.Add(icon);
        row.Children.Add(messageBody);

        return new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { row } };
    }

    private static Viewbox CreateWarningIcon()
    {
        var triangle = new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse("M12,2 L22,21.5 L2,21.5 Z"),
            Fill = WarningFill,
            Stretch = Stretch.Uniform,
        };
        var mark = new TextBlock
        {
            Text = "!",
            Foreground = Brushes.White,
            FontWeight = FontWeight.Bold,
            FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
        };
        var icon = new Grid { Children = { triangle, mark } };
        return new Viewbox
        {
            Width = 32,
            Height = 32,
            Margin = new Thickness(0, 2, 12, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = icon,
        };
    }
}
