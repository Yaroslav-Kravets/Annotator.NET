// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using System.Globalization;
using Annotator.NET.ViewModels;
using Avalonia.Data;
using Avalonia.Data.Converters;

public sealed class EditorToolIsActiveConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not EditorTool current || parameter is not string name)
        {
            return false;
        }

        return Enum.TryParse(name, out EditorTool tool) && current == tool;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not true || parameter is not string name || !Enum.TryParse<EditorTool>(name, out var tool))
        {
            return BindingOperations.DoNothing;
        }

        return tool;
    }
}
