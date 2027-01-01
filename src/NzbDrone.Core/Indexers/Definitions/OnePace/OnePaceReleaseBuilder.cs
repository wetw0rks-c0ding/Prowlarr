using System;
using System.Collections.Generic;
using NLog;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public static class OnePaceReleaseBuilder
    {
        private static readonly DateTime StableFallbackDate = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static IList<ReleaseInfo> Build(string rssXml, string canonicalTableJson)
        {
            return Build(rssXml, canonicalTableJson, null);
        }

        public static IList<ReleaseInfo> Build(string rssXml, string canonicalTableJson, Logger logger)
        {
            var table = OnePaceTable.Parse(canonicalTableJson);
            return Build(rssXml, table, logger);
        }

        public static IList<ReleaseInfo> Build(string rssXml, OnePaceTable table)
        {
            return Build(rssXml, table, null);
        }

        public static IList<ReleaseInfo> Build(string rssXml, OnePaceTable table, Logger logger)
        {
            var parser = new OnePaceParser();
            var items = parser.Parse(rssXml, logger);
            var releases = new List<ReleaseInfo>();

            foreach (var item in items)
            {
                try
                {
                    if (!item.IsEpisode)
                    {
                        logger?.Debug("Skipping non-episode One Pace RSS item {0} - {1}", item.Guid ?? "(unknown guid)", item.Title ?? "(unknown title)");
                        continue;
                    }

                    var resolved = table.Resolve(item.Chapters, item.Crc, item.ArcEpisode != 0 ? item.ArcEpisode : null, item.ArcName, logger);
                    if (resolved == null)
                    {
                        logger?.Warn("Skipping unresolvable One Pace RSS item {0} - {1}", item.Guid ?? "(unknown guid)", item.Title ?? "(unknown title)");
                        continue;
                    }

                    var downloadUrl = !string.IsNullOrWhiteSpace(item.DownloadUrl) ? item.DownloadUrl : item.MagnetUri;
                    if (string.IsNullOrWhiteSpace(downloadUrl) && string.IsNullOrWhiteSpace(item.MagnetUri))
                    {
                        logger?.Warn("Skipping One Pace RSS item without usable download link {0} - {1}", item.Guid ?? "(unknown guid)", item.Title ?? "(unknown title)");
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

                    // Synthetic arcs (e.g. Onigashima S36) re-cover chapters already covered by a
                    // non-synthetic arc (Wano S35) with no CRCs of their own, so an RSS release
                    // titled for the non-synthetic arc resolves there and Sonarr searches for the
                    // synthetic season find nothing. Emit a second entry for the synthetic
                    // mapping (same torrent, distinct guid) so both seasons are searchable.
                    var synthetic = table.ResolveSyntheticByChapters(item.Chapters);
                    if (synthetic != null &&
                        (synthetic.LibrarySeason != resolved.LibrarySeason || synthetic.ArcEpisode != resolved.ArcEpisode))
                    {
                        var syntheticToken = $"S{synthetic.LibrarySeason:00}E{synthetic.ArcEpisode:00}";
                        var syntheticTitle = item.Title ?? string.Empty;
                        if (syntheticTitle.IndexOf(syntheticToken, StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            syntheticTitle = $"{syntheticTitle} {syntheticToken}".Trim();
                        }

                        releases.Add(new TorrentInfo
                        {
                            Guid = $"{release.Guid}#{syntheticToken}",
                            InfoUrl = release.InfoUrl,
                            Title = syntheticTitle,
                            Size = release.Size,
                            DownloadUrl = release.DownloadUrl,
                            MagnetUrl = release.MagnetUrl,
                            InfoHash = release.InfoHash,
                            PublishDate = release.PublishDate,
                            TvdbId = release.TvdbId,
                            Categories = release.Categories,
                            UploadVolumeFactor = release.UploadVolumeFactor
                        });
                    }
                }
                catch (Exception ex)
                {
                    logger?.Warn(ex, "Skipping One Pace RSS item due to processing error {0} - {1}", item.Guid ?? "(unknown guid)", item.Title ?? "(unknown title)");
                }
            }

            return releases;
        }
    }
}
