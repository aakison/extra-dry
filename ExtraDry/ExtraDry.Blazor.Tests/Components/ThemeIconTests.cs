using ExtraDry.Blazor.Components;
using ExtraDry.Core;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http;

namespace ExtraDry.Blazor.Tests.Components;

public class ThemeIconTests
{
    // One test for both icons, the Theme only loads its icons the first time that it is rendered.
    [Fact]
    public void OnlySvgIconsUseTheAtlas()
    {
        using var context = new Bunit.TestContext();
        context.Services.AddSingleton(new HttpClient());
        var icons = new IconInfo[] {
            new("theme-test-png", "/img/role.png", "Png Icon"),
            new("theme-test-svg", "/img/role.svg", "Svg Icon"),
        };

        var fragment = context.RenderComponent<Theme>(parameters => parameters
            .Add(e => e.Icons, icons)
            .AddChildContent<Icon>(icon => icon.Add(e => e.Key, "theme-test-png"))
            .AddChildContent<Icon>(icon => icon.Add(e => e.Key, "theme-test-svg")));

        var img = Assert.Single(fragment.FindAll("img"));
        Assert.Equal("/img/role.png", img.GetAttribute("src"));
        var use = Assert.Single(fragment.FindAll("svg use"));
        Assert.EndsWith("#theme-test-svg", use.GetAttribute("href"));
    }
}
