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
  ""tableVersion"": 1,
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
