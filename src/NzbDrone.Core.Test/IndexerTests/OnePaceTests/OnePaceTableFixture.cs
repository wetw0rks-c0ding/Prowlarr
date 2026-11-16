using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Indexers.Definitions.OnePace;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.OnePaceTests
{
    [TestFixture]
    public class OnePaceTableFixture : CoreTest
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
    },
    {
      ""part"": null, ""librarySeason"": 36, ""title"": ""Onigashima"", ""originaltitle"": ""Onigashima"", ""shortcode"": """", ""mkvcode"": """",
      ""aliases"": [""Onigashima"", ""Onigashima Paced""], ""mangaChapters"": null, ""animeEpisodes"": null, ""seasonFolderPattern"": """", ""synthetic"": true,
      ""episodes"": [
        { ""arcEpisode"": 1, ""librarySeason"": 36, ""part"": null, ""mangaChapters"": ""977-978"", ""animeEpisodes"": null, ""standardCrc32"": ""A0000E11"", ""extendedCrc32"": null, ""hashes"": { ""crc32"": ""A0000E11"" }, ""extended"": false, ""released"": null, ""duration"": null, ""outdated"": false, ""invariantTitle"": null, ""sourceTitle"": ""[One Pace][977-978] Onigashima 01 [1080p][A0000E11].mkv"" }
      ]
    },
    {
      ""part"": 36, ""librarySeason"": 37, ""title"": ""Egghead"", ""originaltitle"": ""Egghead"", ""shortcode"": """", ""mkvcode"": """",
      ""aliases"": [""Egghead""], ""mangaChapters"": null, ""animeEpisodes"": null, ""seasonFolderPattern"": """", ""synthetic"": false,
      ""episodes"": [
        { ""arcEpisode"": 1, ""librarySeason"": 37, ""part"": 36, ""mangaChapters"": ""1058-1059"", ""animeEpisodes"": null, ""standardCrc32"": ""A0000E75"", ""extendedCrc32"": null, ""hashes"": { ""crc32"": ""A0000E75"" }, ""extended"": false, ""released"": null, ""duration"": null, ""outdated"": false, ""invariantTitle"": null, ""sourceTitle"": ""[One Pace][1058-1059] Egghead 01 [1080p][A0000E75].mkv"" }
      ]
    }
  ]
}";

        [Test]
        public void LoadsCanonicalTable_ByVersionedSource()
        {
            var table = OnePaceTable.Parse(SampleTable);

            table.ReservedSeriesId.Should().Be("9000000");
            table.Source.Commit.Should().Be("10f9ff4cae297d8015e44675f25355cb247855c6");
            table.TableVersion.Should().Be(1);
        }

        [Test]
        public void Join_FishmanIsland_ResolvesToLibrarySeason29_Not31()
        {
            var table = OnePaceTable.Parse(SampleTable);

            var result = table.Resolve(chapters: "607-608", crc32: "C3961CBC", arcEpisode: 3);

            result.Should().NotBeNull();
            result.LibrarySeason.Should().Be(29);
            result.Part.Should().Be(29);
            result.LibrarySeason.Should().NotBe(31);
        }

        [Test]
        public void Join_S36_Onigashima_FileDriven()
        {
            var table = OnePaceTable.Parse(SampleTable);

            var result = table.Resolve(chapters: "977-978", crc32: "A0000E11", arcEpisode: 1);

            result.Should().NotBeNull();
            result.LibrarySeason.Should().Be(36);
            result.Title.Should().Be("Onigashima");
        }

        [Test]
        public void Join_DivergentArcs_UseLibrarySeason()
        {
            var table = OnePaceTable.Parse(SampleTable);

            var result = table.Resolve(chapters: "1058-1059", crc32: "A0000E75", arcEpisode: 1);

            result.Should().NotBeNull();
            result.LibrarySeason.Should().Be(37);
            result.Part.Should().Be(36);
        }

        [Test]
        public void Resolve_UnknownCrcOnly_ReturnsNull()
        {
            var table = OnePaceTable.Parse(SampleTable);

            var result = table.Resolve(crc32: "DEADBEEF");

            result.Should().BeNull();
        }

        [Test]
        public void Resolve_UnknownChaptersOnly_ReturnsNull()
        {
            var table = OnePaceTable.Parse(SampleTable);

            var result = table.Resolve(chapters: "999-1000");

            result.Should().BeNull();
        }

        [Test]
        public void Resolve_KnownCrc_StillResolves()
        {
            var table = OnePaceTable.Parse(SampleTable);

            var result = table.Resolve(crc32: "C3961CBC");

            result.Should().NotBeNull();
            result.LibrarySeason.Should().Be(29);
            result.ArcEpisode.Should().Be(3);
        }

        [Test]
        public void Resolve_KnownChapters_StillResolves()
        {
            var table = OnePaceTable.Parse(SampleTable);

            var result = table.Resolve(chapters: "607-608");

            result.Should().NotBeNull();
            result.LibrarySeason.Should().Be(29);
            result.ArcEpisode.Should().Be(3);
        }
    }
}
