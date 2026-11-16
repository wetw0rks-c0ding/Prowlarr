using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using NUnit.Framework;
using NLog;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.Indexers.Definitions.OnePace;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerTests.OnePaceTests
{
    [TestFixture]
    public class OnePaceTask4Fixture : CoreTest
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
      ""part"": 29, ""librarySeason"": 29, ""title"": ""Fishman Island"", ""originaltitle"": ""Fishman Island"", ""aliases"": [""Fishman Island""], ""synthetic"": false,
      ""episodes"": [
        { ""arcEpisode"": 3, ""librarySeason"": 29, ""part"": 29, ""mangaChapters"": ""607-608"", ""standardCrc32"": ""C3961CBC"", ""extendedCrc32"": null, ""extended"": false, ""outdated"": false }
      ]
    }
  ]
}";

        [Test]
        public void Binding_Fallback_TitleParsedOnePace_ResolvesReservedSeries()
        {
            var rss = ReadAllText(@"Files/Indexers/OnePace/onepace_rss.xml");
            var releases = OnePaceReleaseBuilder.Build(rss, SampleTable);

            releases.Should().NotBeEmpty();

            foreach (var release in releases)
            {
                // Binding fallback: title must retain [One Pace] marker and SxxExx tokens
                // so Sonarr's title parser can resolve to the reserved One Pace series
                // even when tvdbid binding is absent/ignored.
                release.Title.Should().Contain("[One Pace]", "fallback title parsing requires the One Pace marker");
                release.Title.Should().MatchRegex(@"S\d{2}E\d{2}", "fallback title parsing requires season/episode tokens");
            }

            // Even if a consumer ignores tvdbid, the emitted title still identifies the reserved series context.
            var fishman = releases.Single(r => r.Title.Contains("Fishman Island", StringComparison.OrdinalIgnoreCase) && r.Title.Contains("03"));
            fishman.Title.Should().StartWith("[One Pace]", "marker should be present for title-based resolution");
            fishman.Title.Should().Contain("S29E03");
        }

        [Test]
        public void TorznabNewznabXml_IsValidAndSonarrParseable()
        {
            var rss = ReadAllText(@"Files/Indexers/OnePace/onepace_rss.xml");
            var releases = OnePaceReleaseBuilder.Build(rss, SampleTable).ToList();

            // Exercise the real serializer Prowlarr uses for Torznab/Newznab responses.
            var results = new NewznabResults { Releases = releases };
            var xml = results.ToXml(DownloadProtocol.Torrent);

            var doc = XDocument.Parse(xml);
            var items = doc.Descendants("item").ToList();
            items.Should().NotBeEmpty();

            XNamespace torznabNs = "http://torznab.com/schemas/2015/feed";

            var fishman = items.Single(i => ((string)i.Element("title") ?? string.Empty).Contains("Fishman Island", StringComparison.OrdinalIgnoreCase)
                                            && ((string)i.Element("title") ?? string.Empty).Contains("03"));

            var title = (string)fishman.Element("title");
            title.Should().Contain("[One Pace]");
            title.Should().Contain("S29E03");

            long.Parse((string)fishman.Element("size")).Should().Be(34073);

            var enclosure = fishman.Element("enclosure");
            enclosure.Should().NotBeNull();
            ((string)enclosure.Attribute("url")).Should().NotBeNullOrWhiteSpace();
            long.Parse((string)enclosure.Attribute("length")).Should().Be(34073);
            ((string)enclosure.Attribute("type")).Should().Be("application/x-bittorrent");

            var magnetOrLink = (string)fishman.Element("link");
            magnetOrLink.Should().NotBeNullOrWhiteSpace();

            var pubDate = (string)fishman.Element("pubDate");
            pubDate.Should().NotBeNullOrWhiteSpace();

            fishman.Elements("category").Select(c => (string)c).Should().NotBeEmpty();

            var tvdbIdAttr = fishman.Elements(torznabNs + "attr")
                                     .SingleOrDefault(a => (string)a.Attribute("name") == "tvdbid");
            tvdbIdAttr.Should().NotBeNull("reserved series id must be present where Prowlarr emits it");
            ((string)tvdbIdAttr.Attribute("value")).Should().Be("9000000");
        }

        [Test]
        public void MalformedOrUnknownItems_SkippedWithWarning_NoCrash()
        {
            var rss = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/"">
  <channel>
    <item>
      <title>[One Pace][607-608] Fishman Island 03 [1080p][C3961CBC]</title>
      <guid>good-item</guid>
      <link>https://onepace.net/download/fishman-island-03.torrent</link>
      <pubDate>Sat, 15 Nov 2025 12:00:00 +0000</pubDate>
      <enclosure url=""https://onepace.net/download/fishman-island-03.torrent"" length=""34073"" type=""application/x-bittorrent"" />
      <torrent:infoHash>C3961CBC00000000000000000000000000000000</torrent:infoHash>
    </item>
    <item>
      <title>[One Pace][9999-9999] Unknown Arc 99 [1080p][DEADBEEF]</title>
      <guid>unknown-item</guid>
      <link>https://onepace.net/download/unknown.torrent</link>
      <enclosure url=""https://onepace.net/download/unknown.torrent"" length=""123"" type=""application/x-bittorrent"" />
      <torrent:infoHash>DEADBEEF00000000000000000000000000000000</torrent:infoHash>
    </item>
    <item>
      <title>[One Pace][607-608] Fishman Island 04 [1080p][BADBAD00]</title>
      <guid>unresolvable-no-link</guid>
      <torrent:infoHash>BADBAD0000000000000000000000000000000000</torrent:infoHash>
    </item>
  </channel>
</rss>";

            var config = LogManager.Configuration ?? new NLog.Config.LoggingConfiguration();
            var target = new NLog.Targets.MemoryTarget("onepace-task4") { Layout = "${level}|${message}" };
            config.AddTarget(target);
            config.AddRuleForAllLevels(target, "OnePace.Task4.Test");
            LogManager.Configuration = config;

            var logger = LogManager.GetLogger("OnePace.Task4.Test");

            IList<ReleaseInfo> releases = null;
            Action act = () => releases = OnePaceReleaseBuilder.Build(rss, SampleTable, logger);

            act.Should().NotThrow();
            releases.Should().NotBeNull();
            releases.Should().HaveCount(1, "only the good, resolvable item should be returned");
            releases.Single().Guid.Should().Be("good-item");

            target.Logs.Should().Contain(l => l.StartsWith("Warn|", StringComparison.Ordinal),
                "malformed or unknown/unresolvable items should be skipped with a warning");

            ExceptionVerification.ExpectedWarns(2);
        }
    }
}
