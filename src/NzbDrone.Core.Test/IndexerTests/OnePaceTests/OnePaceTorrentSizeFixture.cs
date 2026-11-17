using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Definitions.OnePace;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerTests.OnePaceTests
{
    [TestFixture]
    public class OnePaceTorrentSizeFixture : CoreTest
    {
        private const string SampleTable = @"{
  ""schemaVersion"": 1,
  ""tableVersion"": 2,
  ""generatedAt"": ""2026-11-16T07:08:14Z"",
  ""canonicalUrl"": ""https://piracyhub.win/onepace/onepace-arcs.v1.json"",
  ""reservedSeriesId"": ""9000000"",
  ""seriesTitle"": ""One Pace"",
  ""arcs"": [
    {
      ""part"": 29, ""librarySeason"": 29, ""title"": ""Fishman Island"", ""aliases"": [""Fishman Island""], ""synthetic"": false,
      ""episodes"": [
        { ""arcEpisode"": 3, ""librarySeason"": 29, ""part"": 29, ""mangaChapters"": ""607-608"", ""standardCrc32"": ""C3961CBC"", ""extendedCrc32"": null, ""extended"": false, ""outdated"": false, ""invariantTitle"": null, ""sourceTitle"": null }
      ]
    }
  ]
}";

        private const long EnclosureSize = 34073;
        private const long RealSize = 524288000;

        private OnePaceSizeResolver _resolver;
        private Mock<IIndexerHttpClient> _http;

        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IAppFolderInfo>()
                  .SetupGet(c => c.AppDataFolder)
                  .Returns(TempFolder);

            _http = Mocker.GetMock<IIndexerHttpClient>();
            var store = OnePaceFileSizeStore.For(Mocker.GetMock<IAppFolderInfo>().Object, TestLogger);
            _resolver = new OnePaceSizeResolver(_http.Object, store, TestLogger);
        }

        [Test]
        public void Bencode_SingleFile_LengthParsed()
        {
            var torrent = BDict(("info", BDict(
                ("length", BInt(RealSize)),
                ("name", BStr("episode.mkv")))));

            OnePaceBencode.TryGetTotalSize(torrent, out var size).Should().BeTrue();
            size.Should().Be(RealSize);
        }

        [Test]
        public void Bencode_MultiFile_SumParsed()
        {
            // "pieces" is binary and contains bytes that look like bencode tokens; it must be skipped by length.
            var binaryPieces = BStrBytes(new byte[] { (byte)'d', (byte)'3', (byte)':', (byte)'i', (byte)'e', 0x00, 0xFF });

            var torrent = BDict(("info", BDict(
                ("pieces", binaryPieces),
                ("files", BList(
                    BDict(("length", BInt(100000000)), ("path", BList(BStr("a.mkv")))),
                    BDict(("length", BInt(200000000)), ("path", BList(BStr("b.mkv")))))),
                ("name", BStr("arc")))));

            OnePaceBencode.TryGetTotalSize(torrent, out var size).Should().BeTrue();
            size.Should().Be(300000000);
        }

        [Test]
        public void RealSize_ReplacesEnclosureLength()
        {
            var infoHash = "REALSIZE00000000000000000000000000000001";
            SetupTorrentResponse(infoHash, SingleFileTorrent(RealSize));

            var releases = Parse(infoHash);

            releases.Should().HaveCount(1);
            releases.Single().Size.Should().Be(RealSize);
            releases.Single().Size.Should().NotBe(EnclosureSize);
        }

        [Test]
        public void SecondSearch_UsesCache_NoHttpCalls()
        {
            var infoHash = "CACHEHASH00000000000000000000000000000002";
            SetupTorrentResponse(infoHash, SingleFileTorrent(RealSize));

            var parser = Parser();
            parser.ParseResponse(Response(infoHash));
            var second = parser.ParseResponse(Response(infoHash));

            second.Single().Size.Should().Be(RealSize);
            _http.Verify(c => c.Execute(It.Is<HttpRequest>(r => r.Url.ToString().Contains(".torrent"))), Times.Once);
        }

        [TestCase("500")]
        [TestCase("html")]
        [TestCase("garbage")]
        public void TorrentFetchFailure_FallsBackToEnclosureLength(string failure)
        {
            var infoHash = "FAILHASH" + failure.PadRight(32, '0');
            var request = new HttpRequest($"https://onepace.net/torrents/{infoHash}.torrent");

            HttpResponse response;
            switch (failure)
            {
                case "500":
                    response = new HttpResponse(request, new HttpHeader(), new CookieCollection(), "error", 0, HttpStatusCode.InternalServerError);
                    break;
                case "html":
                    response = new HttpResponse(request, new HttpHeader(), new CookieCollection(), "<html><body>Cloudflare challenge</body></html>");
                    break;
                default:
                    response = new HttpResponse(request, new HttpHeader(), new CookieCollection(), Encoding.ASCII.GetBytes("d4:info this is not bencode e"));
                    break;
            }

            _http.Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.ToString().Contains(".torrent"))))
                 .Returns(response);

            var releases = Parse(infoHash);

            releases.Should().HaveCount(1);
            releases.Single().Size.Should().Be(EnclosureSize);

            // The resolver logs one Warn because the size fetch failed and the
            // enclosure length was kept; declare it so teardown sees no unexpected log.
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void CorruptCacheFile_StartsEmpty_WithoutThrowing()
        {
            // Use a path Setup has not registered: ForPath returns the already-created
            // instance for the registered path, which would skip Load() entirely and never
            // exercise the corrupt-file branch.
            var cacheFolder = Path.Combine(TempFolder, "corrupt-cache");
            Directory.CreateDirectory(cacheFolder);
            var path = Path.Combine(cacheFolder, OnePaceFileSizeStore.CacheFileName);
            File.WriteAllText(path, "{ this is not json ");

            var store = OnePaceFileSizeStore.ForPath(path, TestLogger);

            store.TryGet("anything", out _).Should().BeFalse();

            // Loading the unreadable file logs exactly one Warn; declare it so teardown
            // sees no unexpected log and the corrupt-file path is proven to have run.
            ExceptionVerification.ExpectedWarns(1);

            store.Set("ABC123", 12345);
            store.TryGet("ABC123", out var value).Should().BeTrue();
            value.Should().Be(12345);

            var text = File.ReadAllText(path);
            text.Should().Contain("schemaVersion");
            text.Should().Contain("12345");
        }

        [Test]
        public void GlobalBudget_StopsFetching_AndFallsBack()
        {
            var clock = new MutableClock();
            var budgetResolver = new OnePaceSizeResolver(_http.Object,
                                                         OnePaceFileSizeStore.For(Mocker.GetMock<IAppFolderInfo>().Object, TestLogger),
                                                         TestLogger,
                                                         maxConcurrency: 4,
                                                         budget: TimeSpan.FromSeconds(10),
                                                         now: () => clock.UtcNow);

            _http.Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.ToString().Contains(".torrent"))))
                 .Returns<HttpRequest>(request =>
                 {
                     clock.Advance(TimeSpan.FromSeconds(4).TotalMilliseconds);
                     return new HttpResponse(request, new HttpHeader(), new CookieCollection(), SingleFileTorrent(RealSize));
                 });

            var releases = Enumerable.Range(0, 8).Select(i => new TorrentInfo
            {
                InfoHash = $"BUDGET{i}00000000000000000000000000000000",
                DownloadUrl = $"https://onepace.net/torrents/BUDGET{i}00000000000000000000000000000000.torrent",
                Size = EnclosureSize
            }).Cast<ReleaseInfo>().ToList();

            var result = budgetResolver.Enrich(releases);

            result.Fetched.Should().BeGreaterThan(0);
            result.Fetched.Should().BeLessThan(8);
            releases.Count(r => r.Size == EnclosureSize).Should().BeGreaterThan(0);
        }

        private IList<ReleaseInfo> Parse(string infoHash)
        {
            return Parser().ParseResponse(Response(infoHash));
        }

        private OnePaceResponseParser Parser()
        {
            var table = OnePaceTable.Parse(SampleTable);
            return new OnePaceResponseParser(new OnePaceSettings(), _http.Object, _ => table, TestLogger, null, _resolver);
        }

        private static IndexerResponse Response(string infoHash)
        {
            var request = new HttpRequest("https://onepace.net/en/releases/rss.xml");
            var rss = $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:torrent=""http://xmlns.ezrss.it/0.1/"">
  <channel>
    <item>
      <title>[One Pace][607-608] Fishman Island 03 [1080p][C3961CBC]</title>
      <guid>guid-{infoHash}</guid>
      <link>https://onepace.net/torrents/{infoHash}.torrent</link>
      <pubDate>Sun, 15 Nov 2026 00:51:14 +0000</pubDate>
      <enclosure url=""https://onepace.net/torrents/{infoHash}.torrent"" length=""{EnclosureSize}"" type=""application/x-bittorrent"" />
      <torrent:infoHash>{infoHash}</torrent:infoHash>
    </item>
  </channel>
</rss>";
            return new IndexerResponse(new IndexerRequest(request),
                                       new HttpResponse(request, new HttpHeader(), new CookieCollection(), rss));
        }

        private void SetupTorrentResponse(string infoHash, byte[] torrent)
        {
            _http.Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.ToString().Contains($"/{infoHash}.torrent"))))
                 .Returns<HttpRequest>(request => new HttpResponse(request, new HttpHeader(), new CookieCollection(), torrent));
        }

        private static byte[] SingleFileTorrent(long length)
        {
            return BDict(("info", BDict(
                ("length", BInt(length)),
                ("name", BStr("episode.mkv")))));
        }

        private static byte[] BInt(long value) => Encoding.ASCII.GetBytes($"i{value}e");

        private static byte[] BStr(string value) => BStrBytes(Encoding.ASCII.GetBytes(value));

        private static byte[] BStrBytes(byte[] value)
        {
            return Concat(Encoding.ASCII.GetBytes($"{value.Length}:"), value);
        }

        private static byte[] BDict(params (string Key, byte[] Value)[] entries)
        {
            var parts = new List<byte[]> { Encoding.ASCII.GetBytes("d") };
            foreach (var entry in entries)
            {
                parts.Add(BStr(entry.Key));
                parts.Add(entry.Value);
            }

            parts.Add(Encoding.ASCII.GetBytes("e"));
            return Concat(parts.ToArray());
        }

        private static byte[] BList(params byte[][] values)
        {
            var parts = new List<byte[]> { Encoding.ASCII.GetBytes("l") };
            parts.AddRange(values);
            parts.Add(Encoding.ASCII.GetBytes("e"));
            return Concat(parts.ToArray());
        }

        private static byte[] Concat(params byte[][] arrays)
        {
            var length = arrays.Sum(a => a.Length);
            var result = new byte[length];
            var offset = 0;
            foreach (var array in arrays)
            {
                Buffer.BlockCopy(array, 0, result, offset, array.Length);
                offset += array.Length;
            }

            return result;
        }

        private sealed class MutableClock
        {
            private long _milliseconds;

            public DateTime UtcNow => new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Interlocked.Read(ref _milliseconds));

            public void Advance(double milliseconds)
            {
                Interlocked.Add(ref _milliseconds, (long)milliseconds);
            }
        }
    }
}
