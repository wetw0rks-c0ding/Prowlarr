using System;
using System.Collections.Generic;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public static class OnePaceReleaseBuilder
    {
        private static readonly DateTime StableFallbackDate = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static IList<ReleaseInfo> Build(string rssXml, string canonicalTableJson)
        {
            var table = OnePaceTable.Parse(canonicalTableJson);
            return Build(rssXml, table);
        }

        public static IList<ReleaseInfo> Build(string rssXml, OnePaceTable table)
        {
            var parser = new OnePaceParser();
            var items = parser.Parse(rssXml);
            var releases = new List<ReleaseInfo>();

            foreach (var item in items)
            {
                var resolved = table.Resolve(item.Chapters, item.Crc, item.ArcEpisode != 0 ? item.ArcEpisode : null, item.ArcName);
                if (resolved == null)
                {
                    continue;
                }

                var downloadUrl = !string.IsNullOrWhiteSpace(item.DownloadUrl) ? item.DownloadUrl : item.MagnetUri;
                if (string.IsNullOrWhiteSpace(downloadUrl) && string.IsNullOrWhiteSpace(item.MagnetUri))
                {
                    continue;
                }

                var title = item.Title ?? string.Empty;
                var seasonEpisode = $"S{resolved.LibrarySeason:00}E{resolved.ArcEpisode:00}";
                if (title.IndexOf(seasonEpisode, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    title = $"{title} {seasonEpisode}".Trim();
                }

                var release = new TorrentInfo
                {
                    Guid = string.IsNullOrWhiteSpace(item.Guid) ? downloadUrl : item.Guid,
                    InfoUrl = "https://onepace.net/",
                    Title = title,
                    Size = item.Size,
                    DownloadUrl = downloadUrl,
                    MagnetUrl = item.MagnetUri,
                    InfoHash = item.InfoHash,
                    PublishDate = item.PublishDate ?? StableFallbackDate,
                    TvdbId = 9000000,
                    Categories = new List<IndexerCategory> { NewznabStandardCategory.TV, NewznabStandardCategory.TVAnime },
                    UploadVolumeFactor = 1
                };

                releases.Add(release);
            }

            return releases;
        }
    }
}
