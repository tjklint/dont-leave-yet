using Jellyfin.Plugin.DontLeaveYet.Detection;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Detection;

public class TmdbKeywordsTests
{
    [Fact]
    public void Ids_match_tmdb_keyword_pages()
    {
        // Checked on themoviedb.org: /keyword/179430 is aftercreditsstinger, /keyword/179431 is duringcreditsstinger.
        Assert.Equal(179430, TmdbKeywords.AfterCreditsId);
        Assert.Equal(179431, TmdbKeywords.DuringCreditsId);
    }

    [Theory]
    [InlineData(new[] { "superhero", "aftercreditsstinger" }, false, true)]
    [InlineData(new[] { "duringcreditsstinger" }, true, false)]
    [InlineData(new[] { "DuringCreditsStinger", " aftercreditsstinger " }, true, true)]
    [InlineData(new[] { "stinger", "credits" }, false, false)]
    [InlineData(new string[0], false, false)]
    public void FromTags_reads_flags(string[] tags, bool mid, bool post)
    {
        Assert.Equal(new CreditsScenes(mid, post), TmdbKeywords.FromTags(tags));
    }

    [Fact]
    public void FromTags_handles_null()
    {
        Assert.Equal(CreditsScenes.None, TmdbKeywords.FromTags(null));
    }

    [Fact]
    public void FromKeywordIds_reads_flags()
    {
        Assert.Equal(new CreditsScenes(true, true), TmdbKeywords.FromKeywordIds([9715, 179431, 179430]));
        Assert.Equal(CreditsScenes.None, TmdbKeywords.FromKeywordIds([9715]));
        Assert.Equal(CreditsScenes.None, TmdbKeywords.FromKeywordIds(null));
    }
}
