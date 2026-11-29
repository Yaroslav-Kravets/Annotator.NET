// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(Annotator.NET.Tests.AvaloniaTestApp))]

namespace Annotator.NET.Tests;

public static class AvaloniaTestApp
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<Annotator.NET.App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
