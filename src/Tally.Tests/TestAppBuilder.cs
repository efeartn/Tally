using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(Tally.Tests.TestAppBuilder))]

namespace Tally.Tests;

public sealed class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<Tally.App.App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false,
            })
            .UseSkia()
            .WithInterFont();
}
