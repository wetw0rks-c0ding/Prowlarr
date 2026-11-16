using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NLog;
using NLog.Config;
using NLog.Targets;
using NUnit.Framework;
using NzbDrone.Core.Indexers.Definitions.OnePace;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerTests.OnePaceTests
{
    [TestFixture]
    public class OnePaceV2IdentityFixture : CoreTest
    {
        private const string TrimmedTableV2 = @"{
  ""schemaVersion"": 1,
  ""tableVersion"": 2,
  ""generatedAt"": ""2026-11-16T21:49:03Z"",
  ""source"": { ""ladyisatisRepo"": ""ladyisatis/one-pace-metadata"", ""ref"": ""v2"", ""commit"": ""10f9ff4cae297d8015e44675f25355cb247855c6"", ""statusVersion"": 0, ""statusLastUpdate"": ""2026-11-15T00:51:14+00:00"" },
  ""canonicalUrl"": ""https://piracyhub.win/onepace/onepace-arcs.v1.json"",
  ""latestUrl"": ""https://piracyhub.win/onepace/latest.json"",
  ""reservedSeriesId"": ""9000000"",
  ""seriesTitle"": ""One Pace"",
  ""arcs"": [
    {
      ""part"": 1,
      ""librarySeason"": 1,
      ""title"": ""Romance Dawn"",
      ""originaltitle"": ""Romance Dawn"",
      ""aliases"": [""Romance Dawn""],
      ""synthetic"": false,
      ""episodes"": [
        {
          ""arcEpisode"": 1,
          ""librarySeason"": 1,
          ""part"": 1,
          ""mangaChapters"": ""1"",
          ""datasetMangaChapters"": null,
          ""standardCrc32"": ""FB72C13F"",
          ""extendedCrc32"": null,
          ""crc32Variants"": [""3B9CE07B"", ""FB72C13F""],
          ""extendedCrc32Variants"": [],
          ""extended"": false,
          ""outdated"": true,
          ""invariantTitle"": ""Romance Dawn, the Dawn of an Adventure"",
          ""onDisk"": true
        }
      ]
    },
    {
      ""part"": 35,
      ""librarySeason"": 35,
      ""title"": ""Wano"",
      ""originaltitle"": ""Wano"",
      ""aliases"": [""Wano""],
      ""synthetic"": false,
      ""episodes"": [
        {
          ""arcEpisode"": 46,
          ""librarySeason"": 35,
          ""part"": 35,
          ""mangaChapters"": ""982-983"",
          ""datasetMangaChapters"": null,
          ""standardCrc32"": ""7392F65E"",
          ""extendedCrc32"": null,
          ""crc32Variants"": [""7392F65E""],
          ""extendedCrc32Variants"": [],
          ""extended"": false,
          ""outdated"": false,
          ""invariantTitle"": ""Thunder"",
          ""onDisk"": true
        }
      ]
    }
  ]
}";

        [Test]
        public void NoCrc_Title_ResolvesByArcAndEpisode()
        {
            var rss = BuildRss("[One Pace][982-983] Wano 46 [1080p]", "nocrc-wano46", "7392F65E00000000000000000000000000000000", "https://onepace.net/download/wano-46.torrent");

            var releases = OnePaceReleaseBuilder.Build(rss, TrimmedTableV2);

            releases.Should().HaveCount(1);
            var release = releases.Single();
            release.Title.Should().Contain("Wano 46");
            release.Title.Should().Contain("S35E46");
            ((TorrentInfo)release).TvdbId.Should().Be(9000000);
        }

        [Test]
        public void VariantCrc_ResolvesToSameEpisode()
        {
            var rss = BuildRss("[One Pace][1] Romance Dawn 01 [1080p][3B9CE07B].mkv", "variant-romance", "3B9CE07B00000000000000000000000000000000", "https://onepace.net/download/romance-01.torrent");

            var releases = OnePaceReleaseBuilder.Build(rss, TrimmedTableV2);

            releases.Should().HaveCount(1);
            var release = releases.Single();
            release.Title.Should().Contain("Romance Dawn 01");
            release.Title.Should().Contain("S01E01");
        }

        [Test]
        public void BatchTitle_IsNotAnEpisode_AndIsSkipped()
        {
            var rss = BuildRss("[One Pace][909-924] Wano Act 1", "batch-act1", "AAAAAAAA00000000000000000000000000000000", "https://onepace.net/download/wano-act1.torrent");

            var config = LogManager.Configuration ?? new LoggingConfiguration();
            var target = new MemoryTarget("onepace-v2-batch") { Layout = "${level}|${message}" };
            config.AddTarget(target);
            config.AddRuleForAllLevels(target, "OnePace.V2.Batch.Test");
            LogManager.Configuration = config;

            var logger = LogManager.GetLogger("OnePace.V2.Batch.Test");

            IList<ReleaseInfo> releases = null;
            Action act = () => releases = OnePaceReleaseBuilder.Build(rss, TrimmedTableV2, logger);

            act.Should().NotThrow();
            releases.Should().NotBeNull();
            releases.Should().BeEmpty();
            target.Logs.Should().NotContain(l => l.StartsWith("Warn|", StringComparison.Ordinal));

            LogManager.Configuration.RemoveTarget("onepace-v2-batch");
        }

        [Test]
        public void UnknownArcAndEpisode_ReturnsNull()
        {
            var table = OnePaceTable.Parse(TrimmedTableV2);

            var result = table.Resolve(chapters: "1111-1112", arcEpisode: 999, arcTitle: "Nonexistent Arc");

            result.Should().BeNull();
        }

        [Test]
        public void UnknownCrcOnly_ReturnsNull()
        {
            var table = OnePaceTable.Parse(TrimmedTableV2);

            var result = table.Resolve(crc32: "DEADBEEF");

            result.Should().BeNull();
        }

        [Test]
        public void UnknownChaptersOnly_ReturnsNull()
        {
            var table = OnePaceTable.Parse(TrimmedTableV2);

            var result = table.Resolve(chapters: "999-1000");

            result.Should().BeNull();
        }

        [Test]
        public void ConflictingChapters_PrefersArcEpisodeMatch()
        {
            var table = OnePaceTable.Parse(TrimmedTableV2);

            var config = LogManager.Configuration ?? new LoggingConfiguration();
            var target = new MemoryTarget("onepace-v2-conflict") { Layout = "${level}|${message}" };
            config.AddTarget(target);
            var rule = new LoggingRule("OnePace.V2.Conflict.Test", LogLevel.Debug, target);
            config.LoggingRules.Add(rule);
            LogManager.Configuration = config;
            LogManager.ReconfigExistingLoggers();

            var logger = LogManager.GetLogger("OnePace.V2.Conflict.Test");

            var result = table.Resolve(chapters: "1", crc32: null, arcEpisode: 46, arcTitle: "Wano", logger: logger);

            result.Should().NotBeNull();
            result.Title.Should().Be("Wano");
            result.ArcEpisode.Should().Be(46);
            result.LibrarySeason.Should().Be(35);
            target.Logs.Should().Contain(l => l.Contains("preferring arc+episode"));

            config.LoggingRules.Remove(rule);
            config.RemoveTarget("onepace-v2-conflict");
            LogManager.Configuration = config;
            LogManager.ReconfigExistingLoggers();
        }

        [Test]
        public void TableVersion_IsTwo()
        {
            var table = OnePaceTable.Parse(TrimmedTableV2);
            table.TableVersion.Should().Be(2);
        }

        [Test]
        public void Resolve_CrcCollision_RefinesByArcAndEpisode()
        {
            const string tableJson = @"{
  ""schemaVersion"": 1,
  ""tableVersion"": 2,
  ""generatedAt"": ""2026-11-16T21:49:03Z"",
  ""source"": { ""ladyisatisRepo"": ""ladyisatis/one-pace-metadata"", ""ref"": ""v2"", ""commit"": ""10f9ff4cae297d8015e44675f25355cb247855c6"", ""statusVersion"": 0, ""statusLastUpdate"": ""2026-11-15T00:51:14+00:00"" },
  ""canonicalUrl"": ""https://piracyhub.win/onepace/onepace-arcs.v1.json"",
  ""latestUrl"": ""https://piracyhub.win/onepace/latest.json"",
  ""reservedSeriesId"": ""9000000"",
  ""seriesTitle"": ""One Pace"",
  ""arcs"": [
    {
      ""part"": 30,
      ""librarySeason"": 30,
      ""title"": ""Arc A"",
      ""originaltitle"": ""Arc A"",
      ""aliases"": [""Arc A""],
      ""synthetic"": false,
      ""episodes"": [
        {
          ""arcEpisode"": 1,
          ""librarySeason"": 30,
          ""part"": 30,
          ""mangaChapters"": ""100-101"",
          ""standardCrc32"": ""ABCDEF12"",
          ""extendedCrc32"": null,
          ""crc32Variants"": [""ABCDEF12""],
          ""extendedCrc32Variants"": [],
          ""extended"": false,
          ""outdated"": false,
          ""onDisk"": true
        }
      ]
    },
    {
      ""part"": 31,
      ""librarySeason"": 31,
      ""title"": ""Arc B"",
      ""originaltitle"": ""Arc B"",
      ""aliases"": [""Arc B""],
      ""synthetic"": false,
      ""episodes"": [
        {
          ""arcEpisode"": 1,
          ""librarySeason"": 31,
          ""part"": 31,
          ""mangaChapters"": ""200-201"",
          ""standardCrc32"": ""ABCDEF12"",
          ""extendedCrc32"": null,
          ""crc32Variants"": [""ABCDEF12""],
          ""extendedCrc32Variants"": [],
          ""extended"": false,
          ""outdated"": false,
          ""onDisk"": true
        }
      ]
    }
  ]
}";

            var table = OnePaceTable.Parse(tableJson);

            var result = table.Resolve(null, "ABCDEF12", 1, "Arc B");

            result.Should().NotBeNull();
            result.LibrarySeason.Should().Be(31);
            result.ArcTitle.Should().Be("Arc B");
            result.ArcEpisode.Should().Be(1);
        }

        private static string BuildRss(string title, string guid, string infoHash, string link)
        {
            return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/"">
  <channel>
    <item>
      <title>{title}</title>
      <guid>{guid}</guid>
      <link>{link}</link>
      <pubDate>Sun, 15 Nov 2026 00:51:14 +0000</pubDate>
      <enclosure url=""{link}"" length=""12345"" type=""application/x-bittorrent"" />
      <torrent:infoHash>{infoHash}</torrent:infoHash>
    </item>
  </channel>
</rss>";
        }
    }
}