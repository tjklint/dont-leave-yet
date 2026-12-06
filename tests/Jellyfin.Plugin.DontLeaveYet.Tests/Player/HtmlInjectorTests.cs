using Jellyfin.Plugin.DontLeaveYet.Player;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Player;

public class HtmlInjectorTests
{
    private const string Page = "<!doctype html><html><head></head><body><div id=\"app\"></div></body></html>";

    [Fact]
    public void Adds_the_script_before_the_body_closes()
    {
        var html = HtmlInjector.Inject(Page, HtmlInjector.ScriptTag("0.3.0.0"));

        Assert.Contains("<script src=\"../DontLeaveYet/client.js?v=0.3.0.0\" defer data-dont-leave-yet></script></body>", html, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Never_adds_it_twice()
    {
        var tag = HtmlInjector.ScriptTag("1");
        var once = HtmlInjector.Inject(Page, tag);

        Assert.Equal(once, HtmlInjector.Inject(once, tag));
    }

    [Fact]
    public void Leaves_pages_without_a_body_alone()
    {
        Assert.Equal("<p>hi</p>", HtmlInjector.Inject("<p>hi</p>", HtmlInjector.ScriptTag("1")));
    }

    [Theory]
    [InlineData("GET", "/web/index.html", true)]
    [InlineData("GET", "/jellyfin/web/index.html", true)]
    [InlineData("GET", "/web/", true)]
    [InlineData("HEAD", "/web/index.html", false)]
    [InlineData("GET", "/web/main.jellyfin.bundle.js", false)]
    [InlineData("GET", "/DontLeaveYet/client.js", false)]
    public void Only_the_web_index_is_touched(string method, string path, bool expected)
    {
        Assert.Equal(expected, HtmlInjector.IsWebIndex(method, path));
    }
}
