using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public static class OnePaceReleaseBuilder
    {
        public static IList<ReleaseInfo> Build(string rssXml, string canonicalTableJson)
        {
            var table = OnePaceTable.Parse(canonicalTableJson);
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

                var title = item.Title ?? string.Empty;
                var seasonEpisode = $"S{resolved.LibrarySeason:00}E{resolved.ArcEpisode:00}";
                if (title.IndexOf(seasonEpisode, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    title = $"{title} {seasonEpisode}".Trim();
                }

                var release = new TorrentInfo
                {
                    Guid = string.IsNullOrWhiteSpace(item.Guid) ? item.DownloadUrl : item.Guid,
                    InfoUrl = "https://onepace.net/",
                    Title = title,
                    Size = item.Size,
                    DownloadUrl = string.IsNullOrWhiteSpace(item.DownloadUrl) ? item.MagnetUri : item.DownloadUrl,
                    MagnetUrl = item.MagnetUri,
                    InfoHash = item.InfoHash,
                    PublishDate = item.PublishDate ?? DateTime.UtcNow,
                    TvdbId = 9000000,
                    Categories = new List<IndexerCategory> { NewznabStandardCategory.TV, NewznabStandardCategory.TVAnime },
                    DownloadVolumeFactor = 0,
                    UploadVolumeFactor = 1
                };

                releases.Add(release);
            }

            return releases;
        }
    }
}
