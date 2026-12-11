// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Services;
using Annotator.NET.Views;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Xunit;

public class UserInteractionServiceTests
{
    [Fact]
    public void ResolveValidationIcon_maps_errors_warnings_and_info()
    {
        var withError = new ValidationResult();
        withError.AddError("err");
        withError.AddWarning("warn");
        Assert.Equal(DialogIcon.Error, UserInteractionService.ResolveValidationIcon(withError));

        var withWarning = new ValidationResult();
        withWarning.AddWarning("warn");
        Assert.Equal(DialogIcon.Warning, UserInteractionService.ResolveValidationIcon(withWarning));

        var clean = new ValidationResult();
        Assert.Equal(DialogIcon.Info, UserInteractionService.ResolveValidationIcon(clean));
    }

    [AvaloniaTheory]
    [InlineData(DialogIcon.Error)]
    [InlineData(DialogIcon.Warning)]
    [InlineData(DialogIcon.Info)]
    [InlineData(DialogIcon.Question)]
    public void BuildAcknowledgmentWindow_renders_icon_and_default_ok_button(DialogIcon icon)
    {
        var w = UserInteractionService.BuildAcknowledgmentWindow("Title", "Message", icon, scroll: false, scrollMaxHeight: 0);

        var viewbox = Assert.Single(w.GetLogicalDescendants().OfType<Viewbox>());
        Assert.Equal(icon, viewbox.Tag);

        var ok = Assert.Single(w.GetLogicalDescendants().OfType<Button>());
        Assert.Equal("OK", ok.Content);
        Assert.True(ok.IsDefault);
    }

    [AvaloniaFact]
    public void BuildAcknowledgmentWindow_with_none_omits_icon()
    {
        var w = UserInteractionService.BuildAcknowledgmentWindow("Title", "Message", DialogIcon.None, scroll: false, scrollMaxHeight: 0);

        Assert.Empty(w.GetLogicalDescendants().OfType<Viewbox>());
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void BuildConfirmWindow_sets_is_default_only_when_requested_and_sets_is_cancel(bool isDefaultConfirm)
    {
        var tcs = new TaskCompletionSource<bool>();
        var w = UserInteractionService.BuildConfirmWindow(
            "Confirm",
            "Proceed?",
            items: null,
            confirmLabel: "Yes",
            cancelLabel: "No",
            DialogIcon.Question,
            isDefaultConfirm,
            tcs);

        var viewbox = Assert.Single(w.GetLogicalDescendants().OfType<Viewbox>());
        Assert.Equal(DialogIcon.Question, viewbox.Tag);

        var buttons = w.GetLogicalDescendants().OfType<Button>().ToList();
        Assert.Equal(2, buttons.Count);
        Assert.Equal("Yes", buttons[0].Content);
        Assert.Equal(isDefaultConfirm, buttons[0].IsDefault);
        Assert.Equal("No", buttons[1].Content);
        Assert.True(buttons[1].IsCancel);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildThreeWayWindow_respects_first_is_default_and_uses_question_icon(bool firstIsDefault)
    {
        var tcs = new TaskCompletionSource<int>();
        var w = UserInteractionService.BuildThreeWayWindow(
            "Title",
            "Message",
            DialogIcon.Question,
            firstLabel: "First",
            firstValue: 1,
            firstIsDefault: firstIsDefault,
            secondLabel: "Second",
            secondValue: 2,
            cancelLabel: "Cancel",
            cancelValue: 0,
            tcs);

        var viewbox = Assert.Single(w.GetLogicalDescendants().OfType<Viewbox>());
        Assert.Equal(DialogIcon.Question, viewbox.Tag);

        var buttons = w.GetLogicalDescendants().OfType<Button>().ToList();
        Assert.Equal(3, buttons.Count);
        Assert.Equal(firstIsDefault, buttons[0].IsDefault);
        Assert.False(buttons[1].IsDefault);
        Assert.True(buttons[2].IsCancel);
    }
}
