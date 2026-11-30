// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.ViewModels;

using Annotator.NET.Models;
using Annotator.NET.Services;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

public partial class ClassEditRowViewModel : ObservableObject
{
    private readonly Color originalColor;
    private readonly string originalHex;

    public ClassEditRowViewModel(int id, string name, Color color, string originalHex)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(originalHex);
        this.Id = id;
        this.name = name;
        this.color = color;
        this.originalColor = color;
        this.originalHex = originalHex;
    }

    public int Id { get; }

    [ObservableProperty]
    private string name;

    [ObservableProperty]
    private Color color;

    public static ClassEditRowViewModel From(LabelClass source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var hex = source.ColorArgb ?? string.Empty;
        if (!Color.TryParse(hex, out var color))
        {
            hex = ClassColors.ForId(source.Id);
            color = Color.Parse(hex);
        }

        return new ClassEditRowViewModel(source.Id, source.Name ?? string.Empty, color, hex);
    }

    public LabelClass ToLabelClass()
    {
        var hex = this.Color.Equals(this.originalColor) ? this.originalHex : ToArgbHex(this.Color);
        return new LabelClass
        {
            Id = this.Id,
            Name = this.Name.Trim(),
            ColorArgb = hex,
        };
    }

    public static string ToArgbHex(Color color)
        => FormattableString.Invariant($"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}");
}
