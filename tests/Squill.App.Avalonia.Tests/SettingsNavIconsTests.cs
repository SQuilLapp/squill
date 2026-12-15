using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Squill.Core;
using Squill.Data;
using Squill.Presentation;
using Avalonia.LogicalTree;
using Squill.App.Avalonia.Views;
using Squill.Platform;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class SettingsNavIconsTests
{
    private static readonly string[] NavNames = ["NavAppearance", "NavEditor", "NavGrid", "NavKeymap", "NavAssistant", "NavAdvanced"];

    [Fact]
    public async Task EachSettingsSectionHasItsOwnIcon()
    {
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "squill-navicons-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            await Headless.Session.Dispatch(() =>
            {
                var services = AppComposition.Create(new TestPlatform(new ProviderRegistry()), new AppPaths(dir));
                var window = new SettingsWindow { DataContext = services.Settings };
                var icons = NavNames
                    .Select(n => window.FindControl<RadioButton>(n)!.GetLogicalDescendants().OfType<global::Avalonia.Controls.Shapes.Path>().Single().Data)
                    .ToArray();

                Assert.Equal(NavNames.Length, icons.Distinct().Count());
                var app = Application.Current!;
                Assert.Same(app.FindResource("SquillIconKeyboard"), icons[3]);
                Assert.Same(app.FindResource("SquillIconSparkle"), icons[4]);
                Assert.Same(app.FindResource("SquillIconSliders"), icons[5]);
            }, TestContext.Current.CancellationToken);
        }
        finally
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }
    }
}
