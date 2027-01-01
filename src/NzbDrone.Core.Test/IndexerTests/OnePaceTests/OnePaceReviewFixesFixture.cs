using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Definitions.OnePace;
using NzbDrone.Core.Indexers.Exceptions;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerTests.OnePaceTests
{
    [TestFixture]
    public class OnePaceReviewFixesFixture : CoreTest
    {
        private const string SampleTable = @"{
  ""schemaVersion"": 1,
  ""tableVersion"": 2,
  ""generatedAt"": ""2026-11-16T07:08:14Z"",
  ""source"": { ""ladyisatisRepo"": ""ladyisatis/one-pace-metadata"", ""ref"": ""v2"", ""commit"": ""abc"", ""statusVersion"": 0, ""statusLastUpdate"": ""2026-11-15T00:51:14+00:00"" },
  ""canonicalUrl"": ""https://piracyhub.win/onepace/onepace-arcs.v1.json"",
  ""latestUrl"": ""https://piracyhub.win/onepace/latest.json"",
  ""reservedSeriesId"": ""9000000"",
  ""seriesTitle"": ""One Pace"",
  ""arcs"": [
    {
      ""part"": 29, ""librarySeason"": 29, ""title"": ""Fishman Island"", ""originaltitle"": ""Fishman Island"", ""aliases"": [""Fishman Island"", ""FI""], ""synthetic"": false,
      ""episodes"": [
        { ""arcEpisode"": 3, ""librarySeason"": 29, ""part"": 29, ""mangaChapters"": ""607-608"", ""standardCrc32"": ""C3961CBC"", ""extendedCrc32"": null, ""extended"": false, ""outdated"": false, ""invariantTitle"": null, ""sourceTitle"": null }
      ]
    },
    {
      ""part"": 36, ""librarySeason"": 37, ""title"": ""Egghead"", ""originaltitle"": ""Egghead"", ""aliases"": [""Egghead""], ""synthetic"": false,
      ""episodes"": [
        { ""arcEpisode"": 1, ""librarySeason"": 37, ""part"": 36, ""mangaChapters"": ""1058-1059"", ""standardCrc32"": ""A0000E75"", ""extendedCrc32"": null, ""extended"": false, ""outdated"": false, ""invariantTitle"": null, ""sourceTitle"": null }
      ]
    }
  ]
}";

        private const string SampleRss = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/"">
  <channel>
    <item>
      <title>[One Pace][607-608] Fishman Island 03 [1080p][C3961CBC]</title>
      <guid>guid-fishman</guid>
      <link>https://onepace.net/download/fishman-island-03.torrent</link>
      <pubDate>Sun, 15 Nov 2026 00:51:14 +0000</pubDate>
      <enclosure url=""https://onepace.net/download/fishman-island-03.torrent"" length=""34073"" type=""application/x-bittorrent"" />
      <torrent:infoHash>C3961CBC00000000000000000000000000000000</torrent:infoHash>
    </item>
    <item>
      <title>[One Pace][1058-1059] Egghead 01 [1080p][A0000E75]</title>
      <guid>guid-egghead</guid>
      <link>https://onepace.net/download/egghead-01.torrent</link>
      <pubDate>Mon, 16 Nov 2026 12:00:00 +0000</pubDate>
      <enclosure url=""https://onepace.net/download/egghead-01.torrent"" length=""12345"" type=""application/x-bittorrent"" />
      <torrent:infoHash>A0000E7500000000000000000000000000000000</torrent:infoHash>
    </item>
  </channel>
</rss>";

        [Test]
        public void Settings_Validate_rejects_blank_and_http_urls()
        {
            var settings = new OnePaceSettings
            {
                BaseUrl = "",
                CanonicalTableUrl = "https://piracyhub.win/onepace/onepace-arcs.v1.json"
            };

            settings.Validate().IsValid.Should().BeFalse();

            settings.BaseUrl = "http://onepace.net/en/releases/rss.xml";
            settings.Validate().IsValid.Should().BeFalse();

            settings.BaseUrl = "https://onepace.net/en/releases/rss.xml";
            settings.CanonicalTableUrl = "http://piracyhub.win/onepace/onepace-arcs.v1.json";
            settings.Validate().IsValid.Should().BeFalse();

            settings.CanonicalTableUrl = "/relative/path.json";
            settings.Validate().IsValid.Should().BeFalse();

            settings.CanonicalTableUrl = "https://piracyhub.win/onepace/onepace-arcs.v1.json";
            settings.Validate().IsValid.Should().BeTrue();
        }

        [Test]
        public void Settings_has_single_feed_url_and_defaults()
        {
            var settings = new OnePaceSettings();
            settings.BaseUrl.Should().Be("https://onepace.net/en/releases/rss.xml");
            settings.CanonicalTableUrl.Should().Be("https://piracyhub.win/onepace/onepace-arcs.v1.json");
            // FeedUrl property removed (single setting); BaseUrl is the feed.
            typeof(OnePaceSettings).GetProperty("FeedUrl").Should().BeNull();
        }

        [Test]
        public void Table_http_error_throws_IndexerException()
        {
            var httpClient = Mocker.GetMock<IIndexerHttpClient>();
            var request = new HttpRequest("https://onepace.net/en/releases/rss.xml");
            var rssResponse = new HttpResponse(request, new HttpHeader(), new CookieCollection(), SampleRss);

            var tableRequest = new HttpRequest("https://piracyhub.win/onepace/onepace-arcs.v1.json");
            var errorResponse = new HttpResponse(tableRequest, new HttpHeader(), new CookieCollection(), "boom", 0, System.Net.HttpStatusCode.InternalServerError);

            httpClient.Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.ToString().Contains("onepace-arcs"))))
                      .Returns(errorResponse);

            var settings = new OnePaceSettings();
            var parser = new OnePaceResponseParser(settings, httpClient.Object);

            Action act = () => parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));

            act.Should().Throw<IndexerException>()
               .Which.Message.Should().Contain("https://piracyhub.win/onepace/onepace-arcs.v1.json")
               .And.Contain("500");
        }

        [Test]
        public void Table_fetch_is_cached_by_provider()
        {
            var calls = 0;
            var table = OnePaceTable.Parse(SampleTable);

            OnePaceTable Provider(string url)
            {
                calls++;
                return table;
            }

            var settings = new OnePaceSettings();
            var httpClient = Mocker.GetMock<IIndexerHttpClient>().Object;
            var parser = new OnePaceResponseParser(settings, httpClient, Provider);

            var request = new HttpRequest("https://onepace.net/en/releases/rss.xml");
            var rssResponse = new HttpResponse(request, new HttpHeader(), new CookieCollection(), SampleRss);

            parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));

            // provider invoked per parse call; caching is responsibility of the provider (OnePace indexer).
            calls.Should().Be(2);

            // Verify OnePace indexer's provider caches across calls.
            var indexer = Mocker.Resolve<OnePace>();
            indexer.Definition = new IndexerDefinition { Name = "OnePace", Settings = new OnePaceSettings() };

            var tableRequest = new HttpRequest("https://piracyhub.win/onepace/onepace-arcs.v1.json");
            var okResponse = new HttpResponse(tableRequest, new HttpHeader(), new CookieCollection(), SampleTable);

            Mocker.GetMock<IIndexerHttpClient>()
                  .Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.ToString().Contains("onepace-arcs"))))
                  .Returns(okResponse);

            var parser1 = (OnePaceResponseParser)indexer.GetParser();
            var parser2 = (OnePaceResponseParser)indexer.GetParser();

            parser1.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            parser2.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));

            Mocker.GetMock<IIndexerHttpClient>()
                  .Verify(c => c.Execute(It.Is<HttpRequest>(r => r.Url.ToString().Contains("onepace-arcs"))), Times.Once);

            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void Criteria_filtering_matches_season_episode_query_and_tvdbid()
        {
            var table = OnePaceTable.Parse(SampleTable);
            var settings = new OnePaceSettings();
            var httpClient = Mocker.GetMock<IIndexerHttpClient>().Object;
            var parser = new OnePaceResponseParser(settings, httpClient, _ => table);

            var request = new HttpRequest("https://onepace.net/en/releases/rss.xml");
            var rssResponse = new HttpResponse(request, new HttpHeader(), new CookieCollection(), SampleRss);

            parser.SetSearchCriteria(new TvSearchCriteria { Season = 29, Episode = "3" });
            var seasonEp = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            seasonEp.Should().HaveCount(1);
            seasonEp.Single().Title.Should().Contain("S29E03");

            parser.SetSearchCriteria(new TvSearchCriteria { Season = 37 });
            var seasonOnly = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            seasonOnly.Should().HaveCount(1);
            seasonOnly.Single().Title.Should().Contain("Egghead");

            parser.SetSearchCriteria(new TvSearchCriteria { SearchTerm = "Egghead" });
            var byQuery = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            byQuery.Should().HaveCount(1);
            byQuery.Single().Title.Should().Contain("Egghead");

            parser.SetSearchCriteria(new TvSearchCriteria { TvdbId = 9000000 });
            var correctId = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            correctId.Should().HaveCount(2);

            parser.SetSearchCriteria(new TvSearchCriteria { TvdbId = 12345 });
            var wrongId = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            wrongId.Should().HaveCount(2);
        }

        [Test]
        public void Season_episode_filters_apply_when_tvdbid_mismatches()
        {
            const string skypieaTable = @"{
  ""schemaVersion"": 1,
  ""tableVersion"": 2,
  ""canonicalUrl"": ""https://piracyhub.win/onepace/onepace-arcs.v1.json"",
  ""seriesTitle"": ""One Pace"",
  ""reservedSeriesId"": ""9000000"",
  ""arcs"": [
    {
      ""part"": 16, ""librarySeason"": 16, ""title"": ""Skypiea"", ""originaltitle"": ""Skypiea"", ""aliases"": [""Skypiea""], ""synthetic"": false,
      ""episodes"": [
        { ""arcEpisode"": 1, ""librarySeason"": 16, ""part"": 16, ""mangaChapters"": ""237-238"", ""standardCrc32"": ""B5B6C7D8"", ""extendedCrc32"": null, ""extended"": false, ""outdated"": false, ""invariantTitle"": null, ""sourceTitle"": null }
      ]
    }
  ]
}";
            const string skypieaRss = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/"">
  <channel>
    <item>
      <title>[One Pace][237-238] Skypiea 01 [1080p][B5B6C7D8]</title>
      <guid>guid-skypiea-01</guid>
      <link>https://onepace.net/download/skypiea-01.torrent</link>
      <pubDate>Sun, 15 Nov 2026 00:51:14 +0000</pubDate>
      <enclosure url=""https://onepace.net/download/skypiea-01.torrent"" length=""34073"" type=""application/x-bittorrent"" />
      <torrent:infoHash>C3961CBC00000000000000000000000000000000</torrent:infoHash>
    </item>
  </channel>
</rss>";

            var table = OnePaceTable.Parse(skypieaTable);
            var settings = new OnePaceSettings();
            var httpClient = Mocker.GetMock<IIndexerHttpClient>().Object;
            var parser = new OnePaceResponseParser(settings, httpClient, _ => table);

            var request = new HttpRequest("https://onepace.net/en/releases/rss.xml");
            var rssResponse = new HttpResponse(request, new HttpHeader(), new CookieCollection(), skypieaRss);

            parser.SetSearchCriteria(new TvSearchCriteria { TvdbId = 81797, Season = 16, Episode = "1" });
            var skypiea = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            skypiea.Should().HaveCount(1);
            skypiea.Single().Title.Should().Contain("S16E01");
        }

        [Test]
        public void ReservedId_tvdb_search_with_series_title_query_returns_release()
        {
            const string wanoTable = @"{
  ""schemaVersion"": 1,
  ""tableVersion"": 2,
  ""canonicalUrl"": ""https://piracyhub.win/onepace/onepace-arcs.v1.json"",
  ""seriesTitle"": ""One Pace"",
  ""reservedSeriesId"": ""9000000"",
  ""arcs"": [
    {
      ""part"": 35, ""librarySeason"": 35, ""title"": ""Wano"", ""originaltitle"": ""Wano"",
      ""aliases"": [""Wano""], ""synthetic"": false,
      ""episodes"": [
        { ""arcEpisode"": 62, ""librarySeason"": 35, ""part"": 35, ""mangaChapters"": ""1012-1013"", ""standardCrc32"": ""562018E8"", ""extendedCrc32"": null, ""extended"": false, ""outdated"": false, ""invariantTitle"": null, ""sourceTitle"": null }
      ]
    }
  ]
}";
            const string wanoRss = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/"">
  <channel>
    <item>
      <title>[One Pace][1012-1013] Wano 62 [1080p][562018E8].mkv</title>
      <guid>guid-wano-62</guid>
      <link>https://onepace.net/download/wano-62.torrent</link>
      <pubDate>Sun, 15 Nov 2026 00:51:14 +0000</pubDate>
      <enclosure url=""https://onepace.net/download/wano-62.torrent"" length=""34073"" type=""application/x-bittorrent"" />
      <torrent:infoHash>562018E8000000000000000000000000000000</torrent:infoHash>
    </item>
  </channel>
</rss>";

            var table = OnePaceTable.Parse(wanoTable);
            var httpClient = Mocker.GetMock<IIndexerHttpClient>().Object;
            var parser = new OnePaceResponseParser(new OnePaceSettings(), httpClient, _ => table);
            var request = new HttpRequest("https://onepace.net/en/releases/rss.xml");
            var rssResponse = new HttpResponse(request, new HttpHeader(), new CookieCollection(), wanoRss);

            // Sonarr always sends the series title as `q` together with the reserved id, season and episode.
            parser.SetSearchCriteria(new TvSearchCriteria
            {
                TvdbId = 9000000,
                Season = 35,
                Episode = "62",
                SearchTerm = "One Pace"
            });
            var matched = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            matched.Should().HaveCount(1);
            matched.Single().Title.Should().Contain("S35E62");

            // A non-reserved tvdb id no longer rejects the series; season/episode filtering is authoritative.
            parser.SetSearchCriteria(new TvSearchCriteria
            {
                TvdbId = 12345,
                Season = 35,
                Episode = "62",
                SearchTerm = "One Pace"
            });
            var wrongSeries = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));
            wrongSeries.Should().HaveCount(1);
            wrongSeries.Single().Title.Should().Contain("S35E62");
        }

        [Test]
        public void Cached_releases_serve_searches_without_http()
        {
            var table = OnePaceTable.Parse(SampleTable);
            var httpClient = Mocker.GetMock<IIndexerHttpClient>();
            IList<ReleaseInfo> built = null;
            var parser = new OnePaceResponseParser(new OnePaceSettings(), httpClient.Object, _ => table, null, r => built = r);

            var request = new HttpRequest("https://onepace.net/en/releases/rss.xml");
            var rssResponse = new HttpResponse(request, new HttpHeader(), new CookieCollection(), SampleRss);

            parser.SetSearchCriteria(new TvSearchCriteria { TvdbId = 9000000 });
            parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), rssResponse));

            // The unfiltered list is what gets cached, so every later search can be answered from it.
            built.Should().NotBeNull();
            built.Should().HaveCount(2);

            var bySeason = OnePaceResponseParser.FromCachedReleases(built, new TvSearchCriteria { Season = 37 });
            bySeason.Releases.Should().HaveCount(1);
            bySeason.Releases.Single().Title.Should().Contain("Egghead");

            var byEpisode = OnePaceResponseParser.FromCachedReleases(built, new TvSearchCriteria { Season = 29, Episode = "3" });
            byEpisode.Releases.Should().HaveCount(1);
            byEpisode.Releases.Single().Title.Should().Contain("S29E03");

            var wrongSeries = OnePaceResponseParser.FromCachedReleases(built, new TvSearchCriteria { TvdbId = 12345 });
            wrongSeries.Releases.Should().HaveCount(2);

            var everything = OnePaceResponseParser.FromCachedReleases(built, new TvSearchCriteria { TvdbId = 9000000 });
            everything.Releases.Should().HaveCount(2);

            httpClient.Verify(c => c.Execute(It.IsAny<HttpRequest>()), Times.Never);
        }

        [Test]
        public void PubDate_is_parsed_with_invariant_culture()
        {
            var original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR");

                var rss = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/"">
  <channel>
    <item>
      <title>[One Pace][607-608] Fishman Island 03 [1080p][C3961CBC]</title>
      <guid>guid-fishman</guid>
      <link>https://onepace.net/download/fishman-island-03.torrent</link>
      <pubDate>Sun, 15 Nov 2026 00:51:14 +0000</pubDate>
      <enclosure url=""https://onepace.net/download/fishman-island-03.torrent"" length=""34073"" type=""application/x-bittorrent"" />
      <torrent:infoHash>C3961CBC00000000000000000000000000000000</torrent:infoHash>
    </item>
  </channel>
</rss>";

                var releases = OnePaceReleaseBuilder.Build(rss, SampleTable);
                releases.Should().HaveCount(1);
                releases.Single().PublishDate.Should().Be(new DateTime(2026, 11, 15, 0, 51, 14, DateTimeKind.Utc));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Test]
        public void Items_without_pubdate_get_stable_fallback_not_now()
        {
            var rss = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/"">
  <channel>
    <item>
      <title>[One Pace][607-608] Fishman Island 03 [1080p][C3961CBC]</title>
      <guid>guid-fishman</guid>
      <link>https://onepace.net/download/fishman-island-03.torrent</link>
      <enclosure url=""https://onepace.net/download/fishman-island-03.torrent"" length=""34073"" type=""application/x-bittorrent"" />
      <torrent:infoHash>C3961CBC00000000000000000000000000000000</torrent:infoHash>
    </item>
  </channel>
</rss>";

            var before = DateTime.UtcNow;
            var releases = OnePaceReleaseBuilder.Build(rss, SampleTable);
            var after = DateTime.UtcNow;

            releases.Should().HaveCount(1);
            var publishDate = releases.Single().PublishDate;
            publishDate.Should().Be(new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            publishDate.Should().BeBefore(before);
        }

        [Test]
        public void Items_without_usable_link_are_skipped()
        {
            var rss = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/"">
  <channel>
    <item>
      <title>[One Pace][607-608] Fishman Island 03 [1080p][C3961CBC]</title>
      <guid>guid-fishman</guid>
      <torrent:infoHash>C3961CBC00000000000000000000000000000000</torrent:infoHash>
    </item>
  </channel>
</rss>";

            var releases = OnePaceReleaseBuilder.Build(rss, SampleTable);
            releases.Should().BeEmpty();
        }
    }
}