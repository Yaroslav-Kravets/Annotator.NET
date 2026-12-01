// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

internal static class ClassColors
{
    private static readonly string[] Palette =
    {
        "#FF4FC3F7", "#FFFFB74D", "#FF81C784", "#FFE57373", "#FFBA68C8", "#FF9575CD",
    };

    public static string ForId(int id)
    {
        var index = id % Palette.Length;
        if (index < 0)
        {
            index += Palette.Length;
        }

        return Palette[index];
    }

    public static bool IsValidHex(string? color)
    {
        if (string.IsNullOrWhiteSpace(color) || color[0] != '#' || (color.Length != 7 && color.Length != 9))
        {
            return false;
        }

        for (var i = 1; i < color.Length; i++)
        {
            if (!char.IsAsciiHexDigit(color[i]))
            {
                return false;
            }
        }

        return true;
    }
}
