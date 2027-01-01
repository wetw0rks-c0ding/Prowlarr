using System;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Definitions.OnePace;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.OnePaceTests
{
    [TestFixture]
    public class OnePaceIndexerFixture : CoreTest<OnePace>
    {
        private const string SampleTable = @"{
  ""schemaVersion"": 1,
  ""tableVersion"": 2,
  ""generatedAt"": ""2026-11-16T07:08:14Z"",
  ""source"": { ""ladyisatisRepo"": ""ladyisatis/one-pace-metadata"", ""ref"": ""v2"", ""commit"": ""10f9ff4cae297d8015e44675f25355cb247855c6"", ""statusVersion"": 0, ""statusLastUpdate"": ""2026-11-15T00:51:14+00:00"" },
  ""canonicalUrl"": ""https://piracyhub.win/onepace/onepace-arcs.v1.json"",
  ""latestUrl"": ""https://piracyhub.win/onepace/latest.json"",
  ""reservedSeriesId"": ""9000000"",
  ""seriesTitle"": ""One Pace"",
  ""arcs"": [
    {
      ""part"": 29, ""librarySeason"": 29, ""title"": ""Fishman Island"", ""originaltitle"": ""Fishman Island"", ""shortcode"": """", ""mkvcode"": """",
      ""aliases"": [""Fishman Island""], ""mangaChapters"": null, ""animeEpisodes"": null, ""seasonFolderPattern"": """", ""synthetic"": false,
      ""episodes"": [
        { ""arcEpisode"": 3, ""librarySeason"": 29, ""part"": 29, ""mangaChapters"": ""607-608"", ""animeEpisodes"": null, ""standardCrc32"": ""C3961CBC"", ""extendedCrc32"": null, ""hashes"": { ""crc32"": ""C3961CBC"" }, ""extended"": false, ""released"": null, ""duration"": null, ""outdated"": false, ""invariantTitle"": ""Fishman Island 03"", ""sourceTitle"": ""[One Pace][607-608] Fishman Island 03 [1080p][C3961CBC].mkv"" }
      ]
    }
  ]
}";

        [SetUp]
        public void Setup()
        {
            Subject.Definition = new IndexerDefinition
            {
                Name = "OnePace",
                Settings = new OnePaceSettings()
            };
        }

        [Test]
        public void Result_StampsReservedId_9000000()
        {
            var rss = ReadAllText(@"Files/Indexers/OnePace/onepace_rss.xml");
            var releases = OnePaceReleaseBuilder.Build(rss, SampleTable);

            releases.Should().NotBeEmpty();
            releases.OfType<TorrentInfo>().Should().OnlyContain(r => r.TvdbId == 9000000);
        }

        [Test]
        public void Result_MapsSeasonEpisode_FromLibrarySeason()
        {
            var rss = ReadAllText(@"Files/Indexers/OnePace/onepace_rss.xml");
            var releases = OnePaceReleaseBuilder.Build(rss, SampleTable);

            var fishman = releases.Single(r => r.Title.Contains("Fishman Island", StringComparison.OrdinalIgnoreCase) && r.Title.Contains("03"));
            fishman.Title.Should().Contain("S29E03");
        }

        [Test]
        public void Result_EmitsSyntheticArcDuplicate_ForOverlappingChapters()
        {
            var table = @"{
  ""schemaVersion"": 1, ""tableVersion"": 2, ""generatedAt"": ""2026-11-16T07:08:14Z"",
  ""source"": { ""ladyisatisRepo"": ""ladyisatis/one-pace-metadata"", ""ref"": ""v2"", ""commit"": ""x"", ""statusVersion"": 0, ""statusLastUpdate"": ""2026-11-15T00:51:14+00:00"" },
  ""canonicalUrl"": ""https://piracyhub.win/onepace/onepace-arcs.v1.json"", ""latestUrl"": ""https://piracyhub.win/onepace/latest.json"",
  ""reservedSeriesId"": ""9000000"", ""seriesTitle"": ""One Pace"",
  ""arcs"": [
    { ""part"": 35, ""librarySeason"": 35, ""title"": ""Wano"", ""originaltitle"": ""Wano"", ""shortcode"": """", ""mkvcode"": """",
      ""aliases"": [""Wano""], ""mangaChapters"": ""909-1057"", ""animeEpisodes"": null, ""seasonFolderPattern"": """", ""synthetic"": false,
      ""episodes"": [
        { ""arcEpisode"": 56, ""librarySeason"": 35, ""part"": 35, ""mangaChapters"": ""1001-1002"", ""animeEpisodes"": null, ""standardCrc32"": ""E58B9A11"", ""extendedCrc32"": null, ""hashes"": { ""crc32"": ""E58B9A11"" }, ""extended"": false, ""released"": null, ""duration"": null, ""outdated"": false, ""invariantTitle"": ""Wano 56"", ""sourceTitle"": ""[One Pace][1001-1002] Wano 56 [1080p][E58B9A11].mkv"" }
      ] },
    { ""part"": null, ""librarySeason"": 36, ""title"": ""Onigashima"", ""originaltitle"": ""Onigashima"", ""shortcode"": """", ""mkvcode"": """",
      ""aliases"": [""Onigashima""], ""mangaChapters"": ""977-1057"", ""animeEpisodes"": null, ""seasonFolderPattern"": """", ""synthetic"": true,
      ""episodes"": [
        { ""arcEpisode"": 21, ""librarySeason"": 36, ""part"": null, ""mangaChapters"": ""1001-1002"", ""animeEpisodes"": null, ""standardCrc32"": null, ""extendedCrc32"": null, ""hashes"": {}, ""extended"": false, ""released"": null, ""duration"": null, ""outdated"": false, ""invariantTitle"": null, ""sourceTitle"": ""[One Pace][1001-1002] Onigashima 21 - Emperors vs. The New Generation.mp4"" }
      ] }
  ]
}";
            var rss = @"<?xml version=""1.0"" encoding=""UTF-8""?><rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/""><channel>
  <item><guid isPermaLink=""false"">urn:btih:4DD76792A4F94F06751A88F93CEFC17515B3B3ED</guid>
  <title>[One Pace][1001-1002] Wano 56 [1080p][E58B9A11].mkv</title>
  <enclosure type=""application/x-bittorrent"" url=""https://onepace.net/torrents/4dd76792a4f94f06751a88f93cefc17515b3b3ed.torrent"" length=""53786""/>
  <torrent:infoHash>4DD76792A4F94F06751A88F93CEFC17515B3B3ED</torrent:infoHash>
  <torrent:magnetURI>magnet:?xt=urn:btih:4DD76792A4F94F06751A88F93CEFC17515B3B3ED</torrent:magnetURI></item>
</channel></rss>";

            var releases = OnePaceReleaseBuilder.Build(rss, table);

            releases.Should().HaveCount(2);
            releases.Should().Contain(r => r.Title.Contains("S35E56"));
            releases.Should().Contain(r => r.Title.Contains("S36E21"));
            releases.Select(r => r.Guid).Should().OnlyHaveUniqueItems();
        }

        [Test]
        public void Indexer_DeclaresCapabilities()
        {
            Subject.Capabilities.Should().NotBeNull();
            Subject.Capabilities.TvSearchParams.Should().Contain(TvSearchParam.Q);
            Subject.Capabilities.TvSearchParams.Should().Contain(TvSearchParam.Season);
            Subject.Capabilities.TvSearchParams.Should().Contain(TvSearchParam.Ep);
            Subject.Capabilities.Categories.SupportedCategories(new[] { NewznabStandardCategory.TV.Id }).Should().NotBeEmpty();
            Subject.Capabilities.Categories.SupportedCategories(new[] { NewznabStandardCategory.TVAnime.Id }).Should().NotBeEmpty();
            Subject.SupportsSearch.Should().BeTrue();

            // RateLimit is a client-side BLOCKING wait keyed on the upstream host, so a large value
            // makes every Sonarr search sleep. It must stay small; repeat traffic is avoided by the
            // parsed-feed cache instead.
            Subject.RateLimit.Should().Be(TimeSpan.FromSeconds(15));
        }
    }
}
