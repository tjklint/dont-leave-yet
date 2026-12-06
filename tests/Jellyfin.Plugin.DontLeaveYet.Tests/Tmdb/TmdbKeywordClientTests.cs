using Jellyfin.Plugin.DontLeaveYet.Detection;
using Jellyfin.Plugin.DontLeaveYet.Tmdb;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Tmdb;

public class TmdbKeywordClientTests
{
    [Fact]
    public void Parses_keyword_ids_from_api_response()
    {
        const string json = """
            {"id":1726,"keywords":[{"id":9715,"name":"superhero"},{"id":179430,"name":"aftercreditsstinger"}]}
            """;

        var ids = TmdbKeywordClient.ParseKeywordIds(json);

        Assert.Equal([9715, 179430], ids);
        Assert.Equal(new CreditsScenes(false, true), TmdbKeywords.FromKeywordIds(ids));
    }

    [Fact]
    public void Missing_or_odd_keywords_array_yields_empty()
    {
        Assert.Empty(TmdbKeywordClient.ParseKeywordIds("""{"id":1}"""));
        Assert.Empty(TmdbKeywordClient.ParseKeywordIds("""{"keywords":null}"""));
    }
}
