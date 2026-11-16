using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Indexers.Definitions.OnePace;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.OnePaceTests
{
    [TestFixture]
    public class OnePaceParserFixture : CoreTest
    {
        private const string RssPath = @"Files/Indexers/OnePace/onepace_rss.xml";

        [Test]
        public void Regular_item_parses_all_fields_including_size_from_enclosure_length()
        {
            var xml = ReadAllText(RssPath);
            var parser = new OnePaceParser();

            var items = parser.Parse(xml);
            var item = items.Single(i => i.InfoHash == "C3961CBC00000000000000000000000000000000");

            item.Size.Should().Be(34073);
            item.Chapters.Should().Be("607-608");
            item.Crc.Should().Be("C3961CBC");
            item.ArcName.Should().Be("Fishman Island");
            item.ArcEpisode.Should().Be(3);
            item.MagnetUri.Should().Contain("magnet:?xt=urn:btih:C3961CBC00000000000000000000000000000000");
            item.DownloadUrl.Should().Be("https://onepace.net/download/fishman-island-03.torrent");
            item.Guid.Should().Be("urn:btih:C3961CBC00000000000000000000000000000000");
            item.Title.Should().Contain("Fishman Island 03");
            item.Title.Should().NotContain("–");
            item.Title.Should().NotContain("[c3961cbc]");
            item.Title.Should().Contain("[C3961CBC]");
        }

        [Test]
        public void CutExtended_And_Outdated_AreMarkedNotAuto()
        {
            var xml = ReadAllText(RssPath);
            var parser = new OnePaceParser();

            var items = parser.Parse(xml);

            var extended = items.Single(i => i.InfoHash == "A0000E7500000000000000000000000000000000");
            extended.Title.Should().Contain("[Extended]");
            extended.IsExtended.Should().BeTrue();

            var outdated = items.Single(i => i.InfoHash == "A0000E1100000000000000000000000000000000");
            outdated.Title.Should().Contain("[Extended]");
            outdated.Title.Should().Contain("[Outdated]");
            outdated.IsOutdated.Should().BeTrue();
        }

        [Test]
        public void MostRestrictiveMarker_Wins()
        {
            var xml = ReadAllText(RssPath);
            var parser = new OnePaceParser();

            var items = parser.Parse(xml);
            var both = items.Single(i => i.InfoHash == "B000000100000000000000000000000000000000");

            both.IsExtended.Should().BeTrue();
            both.IsOutdated.Should().BeTrue();
            both.Title.Should().Contain("[Extended]");
            both.Title.Should().Contain("[Outdated]");
        }

        [Test]
        public void Default_namespace_fixture_parses_production_feed_shape()
        {
            var xml = ReadAllText(@"Files/Indexers/OnePace/onepace_rss_defaultns.xml");
            var parser = new OnePaceParser();

            var items = parser.Parse(xml);

            items.Should().HaveCount(1);
            var item = items.Single();

            item.Title.Should().Be("[One Pace][607-608] Fishman Island 03 [1080p][C3961CBC].mkv");
            item.Guid.Should().Be("urn:btih:C3961CBC00000000000000000000000000000000");
            item.DownloadUrl.Should().Be("https://onepace.net/download/fishman-island-03.torrent");
            item.Size.Should().Be(34073);
            item.InfoHash.Should().Be("C3961CBC00000000000000000000000000000000");
            item.MagnetUri.Should().Contain("magnet:?xt=urn:btih:C3961CBC00000000000000000000000000000000");
            item.Chapters.Should().Be("607-608");
            item.ArcName.Should().Be("Fishman Island");
            item.ArcEpisode.Should().Be(3);
            item.Crc.Should().Be("C3961CBC");
            item.IsExtended.Should().BeFalse();
            item.IsOutdated.Should().BeFalse();
            item.PublishDate.Should().NotBeNull();
        }

        [Test]
        public void No_namespace_fixture_still_parses_backward_compatibility()
        {
            var xml = ReadAllText(RssPath);
            var parser = new OnePaceParser();

            var items = parser.Parse(xml);

            items.Should().HaveCount(4);
            items.Single(i => i.InfoHash == "C3961CBC00000000000000000000000000000000")
                 .ArcName.Should().Be("Fishman Island");
        }
    }
}
