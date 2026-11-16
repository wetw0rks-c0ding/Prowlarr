using System;
using System.Linq;
using System.Reflection;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NLog;
using NLog.Config;
using NLog.Targets;
using NzbDrone.Common.Http;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Definitions.OnePace;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerTests.OnePaceTests
{
    [TestFixture]
    public class OnePaceObservabilityFixture : CoreTest<OnePace>
    {
        private const string TableV2 = @"{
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

        private const string TableV3Mismatch = @"{
  ""schemaVersion"": 1,
  ""tableVersion"": 3,
  ""generatedAt"": ""2026-11-16T07:08:14Z"",
  ""source"": { ""ladyisatisRepo"": ""ladyisatis/one-pace-metadata"", ""ref"": ""v3"", ""commit"": ""deadbeef"", ""statusVersion"": 0, ""statusLastUpdate"": ""2026-11-15T00:51:14+00:00"" },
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

        [SetUp]
        public void Setup()
        {
            Subject.Definition = new IndexerDefinition
            {
                Name = "OnePace",
                Settings = new OnePaceSettings
                {
                    CanonicalTableUrl = "https://piracyhub.win/onepace/onepace-arcs.v1.json"
                }
            };

            ResetStaticState();
        }

        [TearDown]
        public void TearDown()
        {
            ResetStaticState();
        }

        private static void ResetStaticState()
        {
            var type = typeof(OnePace);
            var flags = BindingFlags.Static | BindingFlags.NonPublic;

            type.GetField("_cachedTableUrl", flags)?.SetValue(null, null);
            type.GetField("_tableFetchedAt", flags)?.SetValue(null, default(DateTime));
            type.GetField("_cachedTable", flags)?.SetValue(null, null);
            type.GetField("_cachedReleasesKey", flags)?.SetValue(null, null);
            type.GetField("_cachedReleases", flags)?.SetValue(null, null);
            type.GetField("_releasesFetchedAt", flags)?.SetValue(null, default(DateTime));
            type.GetField("_tableVersionMismatchWarned", flags)?.SetValue(null, false);
        }

        private OnePaceTable InvokeGetCanonicalTable(string tableUrl)
        {
            var method = typeof(OnePace).GetMethod("GetCanonicalTable", BindingFlags.Instance | BindingFlags.NonPublic);
            return (OnePaceTable)method.Invoke(Subject, new object[] { tableUrl });
        }

        private void SetupTableResponse(string tableJson)
        {
            Mocker.GetMock<IIndexerHttpClient>()
                  .Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.ToString().Contains("onepace-arcs"))))
                  .Returns<HttpRequest>(req => new HttpResponse(req, new HttpHeader(), new System.Net.CookieCollection(), tableJson));
        }

        [Test]
        public void TableLoad_LogsInfoOnce_AndDebugOnCacheHit()
        {
            SetupTableResponse(TableV2);

            var config = LogManager.Configuration ?? new LoggingConfiguration();
            var target = new MemoryTarget("onepace-observability-info") { Layout = "${level}|${message}" };
            config.AddTarget(target);
            var rule = new LoggingRule("*", LogLevel.Debug, target);
            config.LoggingRules.Add(rule);
            LogManager.Configuration = config;
            LogManager.ReconfigExistingLoggers();

            try
            {
                var first = InvokeGetCanonicalTable("https://piracyhub.win/onepace/onepace-arcs.v1.json");
                var second = InvokeGetCanonicalTable("https://piracyhub.win/onepace/onepace-arcs.v1.json");

                first.Should().NotBeNull();
                second.Should().BeSameAs(first);

                var infoLines = target.Logs.Where(l => l.StartsWith("Info|") && l.Contains("One Pace canonical table v2 loaded (1 arcs, 1 episodes) from https://piracyhub.win/onepace/onepace-arcs.v1.json")).ToList();
                var debugLines = target.Logs.Where(l => l.StartsWith("Debug|") && l.Contains("One Pace canonical table v2 served from cache")).ToList();

                infoLines.Should().HaveCount(1);
                debugLines.Should().HaveCount(1);
            }
            finally
            {
                config.LoggingRules.Remove(rule);
                config.RemoveTarget("onepace-observability-info");
                LogManager.Configuration = config;
                LogManager.ReconfigExistingLoggers();
            }
        }

        [Test]
        public void TableLoad_MismatchedVersion_WarnsOnceButStillResolves()
        {
            SetupTableResponse(TableV3Mismatch);

            var config = LogManager.Configuration ?? new LoggingConfiguration();
            var target = new MemoryTarget("onepace-observability-warn") { Layout = "${level}|${message}" };
            config.AddTarget(target);
            var rule = new LoggingRule("*", LogLevel.Debug, target);
            config.LoggingRules.Add(rule);
            LogManager.Configuration = config;
            LogManager.ReconfigExistingLoggers();

            try
            {
                var table = InvokeGetCanonicalTable("https://piracyhub.win/onepace/onepace-arcs.v1.json");

                table.Should().NotBeNull();
                table.TableVersion.Should().Be(3);

                var resolved = table.Resolve(chapters: "607-608", crc32: "C3961CBC", arcEpisode: 3);
                resolved.Should().NotBeNull();
                resolved.LibrarySeason.Should().Be(29);
                resolved.ArcEpisode.Should().Be(3);

                var warnLines = target.Logs.Where(l => l.StartsWith("Warn|") && l.Contains("One Pace canonical table v3 differs from expected v2; mapping may be incorrect")).ToList();
                var infoLines = target.Logs.Where(l => l.StartsWith("Info|") && l.Contains("One Pace canonical table v3 loaded (1 arcs, 1 episodes) from https://piracyhub.win/onepace/onepace-arcs.v1.json")).ToList();

                warnLines.Should().HaveCount(1);
                infoLines.Should().HaveCount(1);

                ExceptionVerification.ExpectedWarns(1);
            }
            finally
            {
                config.LoggingRules.Remove(rule);
                config.RemoveTarget("onepace-observability-warn");
                LogManager.Configuration = config;
                LogManager.ReconfigExistingLoggers();
            }
        }
    }
}
