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
    private const double ListDialogWidth = 460;
    private const double MessageMaxWidth = 300;
    private const double ListMessageMaxWidth = 380;
    private const double ListScrollMaxHeight = 180;
    private static readonly IBrush WarningFill = new SolidColorBrush(Color.Parse("#E6A817"));
    private static readonly IBrush ListBorderBrush = new SolidColorBrush(Color.Parse("#40808080"));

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
        return this.ShowConfirmAsync(title, message, items: null, confirmLabel: "Yes", cancelLabel: "No");
    }

    public Task<bool> ConfirmWithListAsync(
        string title,
        string message,
        IReadOnlyList<string> items,
        string confirmLabel,
        string cancelLabel)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentException.ThrowIfNullOrWhiteSpace(confirmLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(cancelLabel);
        return this.ShowConfirmAsync(title, message, items, confirmLabel, cancelLabel);
    }

    public Task<UnsavedChangesChoice> ConfirmUnsavedChangesAsync(string title, string message)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        return this.ShowUnsavedChangesAsync(title, message);
    }

    private async Task<UnsavedChangesChoice> ShowUnsavedChangesAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource<UnsavedChangesChoice>();
        var w = CreateDialogWindow(title, DialogWidth);
        var stack = CreateMessageStack(message, MessageMaxWidth, scroll: false, scrollMaxHeight: 0);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var save = new Button { Content = "Save" };
        var discard = new Button { Content = "Discard" };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        save.Click += (_, _) =>
        {
            tcs.TrySetResult(UnsavedChangesChoice.Save);
            w.Close();
        };
        discard.Click += (_, _) =>
        {
            tcs.TrySetResult(UnsavedChangesChoice.Discard);
            w.Close();
        };
        cancel.Click += (_, _) =>
        {
            tcs.TrySetResult(UnsavedChangesChoice.Cancel);
            w.Close();
        };
        w.Closed += (_, _) => tcs.TrySetResult(UnsavedChangesChoice.Cancel);
        buttons.Children.Add(save);
        buttons.Children.Add(discard);
        buttons.Children.Add(cancel);
        stack.Children.Add(buttons);
        w.Content = stack;
        await w.ShowDialog(this.owner);
        return await tcs.Task;
    }

    private async Task ShowAcknowledgmentAsync(string title, string message, bool scroll, double scrollMaxHeight)
    {
        var w = CreateDialogWindow(title, DialogWidth);
        var stack = CreateMessageStack(message, MessageMaxWidth, scroll, scrollMaxHeight);
        var ok = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => w.Close();
        stack.Children.Add(ok);
        w.Content = stack;
        await w.ShowDialog(this.owner);
    }

    private async Task<bool> ShowConfirmAsync(
        string title,
        string message,
        IReadOnlyList<string>? items,
        string confirmLabel,
        string cancelLabel)
    {
        var hasItems = items is { Count: > 0 };
        var tcs = new TaskCompletionSource<bool>();
        var w = CreateDialogWindow(title, hasItems ? ListDialogWidth : DialogWidth);
        var stack = CreateMessageStack(
            message,
            hasItems ? ListMessageMaxWidth : MessageMaxWidth,
            scroll: false,
            scrollMaxHeight: 0);
        if (hasItems)
        {
            stack.Children.Add(CreateItemsList(items!));
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var confirm = new Button { Content = confirmLabel };
        var cancel = new Button { Content = cancelLabel, IsCancel = true };
        confirm.Click += (_, _) =>
        {
            tcs.TrySetResult(true);
            w.Close();
        };
        cancel.Click += (_, _) =>
        {
            tcs.TrySetResult(false);
            w.Close();
        };
        w.Closed += (_, _) => tcs.TrySetResult(false);
        buttons.Children.Add(confirm);
        buttons.Children.Add(cancel);
        stack.Children.Add(buttons);
        w.Content = stack;
        await w.ShowDialog(this.owner);
        return await tcs.Task;
    }

    private static Control CreateItemsList(IReadOnlyList<string> items)
    {
        var listPanel = new StackPanel { Spacing = 4 };
        foreach (var item in items)
        {
            listPanel.Children.Add(new TextBlock
            {
                Text = $"• {item}",
                TextWrapping = TextWrapping.Wrap,
            });
        }

        return new Border
        {
            BorderBrush = ListBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8),
            Child = new ScrollViewer
            {
                Content = listPanel,
                MaxHeight = ListScrollMaxHeight,
            },
        };
    }

    private static Window CreateDialogWindow(string title, double width)
        => new()
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
        };

    private static StackPanel CreateMessageStack(
        string message,
        double messageMaxWidth,
        bool scroll,
        double scrollMaxHeight)
    {
        var text = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = messageMaxWidth,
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
