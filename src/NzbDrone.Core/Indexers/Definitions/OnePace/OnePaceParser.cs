using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NLog;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public class OnePaceParser
    {
        private static readonly XNamespace TorrentNs = "http://xmlns.ezrss.it/0.1/";
        private static readonly Regex EpisodeTitleRegex = new(@"^\[One Pace\]\[(?<chapters>[^\]]+)\]\s*(?<arc>.+?)\s+(?<ep>\d+)(?:\s*v\d+)?(?:\s*\[.*)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex BatchTitleRegex = new(@"\[One Pace\]\[(?<chapters>[^\]]+)\]\s*(?<arc>.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex BracketCrcRegex = new(@"\[(?<crc>[0-9A-Fa-f]{8})\]", RegexOptions.Compiled);

        public IList<OnePaceRssItem> Parse(string xml)
        {
            return Parse(xml, null);
        }

        public IList<OnePaceRssItem> Parse(string xml, Logger logger)
        {
            var result = new List<OnePaceRssItem>();
            if (string.IsNullOrWhiteSpace(xml))
            {
                return result;
            }

            var doc = XDocument.Parse(xml);
            var items = Children(doc, "item");

            foreach (var item in items)
            {
                try
                {
                    var parsed = ParseItem(item);
                    if (parsed != null)
                    {
                        result.Add(parsed);
                    }
                }
                catch (Exception ex)
                {
                    var guid = (string)Child(item, "guid") ?? "(unknown guid)";
                    var title = (string)Child(item, "title") ?? "(unknown title)";
                    logger?.Warn(ex, "Skipping malformed One Pace RSS item {0} - {1}", guid, title);
                }
            }

            return result;
        }

        private static OnePaceRssItem ParseItem(XElement item)
        {
            var rawTitle = (string)Child(item, "title") ?? string.Empty;
            var normalizedTitle = NormalizeTitle(rawTitle);

            var categories = Children(item, "category").Select(c => ((string)c ?? string.Empty).Trim()).ToList();
            var isExtended = categories.Any(c => string.Equals(c, "cut/extended", StringComparison.OrdinalIgnoreCase));
            var isOutdated = categories.Any(c => string.Equals(c, "outdated", StringComparison.OrdinalIgnoreCase));

            var markedTitle = ApplyMarkers(normalizedTitle, isExtended, isOutdated);

            var chapters = string.Empty;
            var arcName = string.Empty;
            var arcEpisode = 0;
            var crc = string.Empty;
            var isEpisode = false;

            var crcMatch = BracketCrcRegex.Matches(normalizedTitle).Cast<Match>().LastOrDefault();
            if (crcMatch != null)
            {
                crc = crcMatch.Groups["crc"].Value.ToUpperInvariant();
            }

            var episodeMatch = EpisodeTitleRegex.Match(normalizedTitle);
            if (episodeMatch.Success)
            {
                chapters = NormalizeChapters(episodeMatch.Groups["chapters"].Value);
                arcName = episodeMatch.Groups["arc"].Value.Trim();
                int.TryParse(episodeMatch.Groups["ep"].Value, out arcEpisode);

                if (arcName.EndsWith(" Act", StringComparison.OrdinalIgnoreCase))
                {
                    arcName = $"{arcName} {arcEpisode}".Trim();
                    arcEpisode = 0;
                    isEpisode = false;
                }
                else
                {
                    isEpisode = arcEpisode > 0;
                }
            }
            else
            {
                var batchMatch = BatchTitleRegex.Match(normalizedTitle);
                if (batchMatch.Success)
                {
                    chapters = NormalizeChapters(batchMatch.Groups["chapters"].Value);
                    arcName = batchMatch.Groups["arc"].Value.Trim();
                    arcEpisode = 0;
                    isEpisode = false;
                }
                else
                {
                    chapters = ExtractChapters(normalizedTitle);
                }
            }

            var enclosure = Child(item, "enclosure");
            long.TryParse(Attr(enclosure, "length"), out var size);

            var downloadUrl = Attr(enclosure, "url") ?? (string)Child(item, "link") ?? string.Empty;
            var infoHash = ((string)Child(item, "infoHash", TorrentNs) ?? string.Empty).Trim().ToUpperInvariant();
            var magnet = (string)Child(item, "magnetURI", TorrentNs) ?? string.Empty;
            var guid = (string)Child(item, "guid") ?? string.Empty;
            DateTime? publishDate = null;
            var pubDateValue = (string)Child(item, "pubDate");
            if (DateTimeOffset.TryParse(pubDateValue, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces, out var parsedDate))
            {
                publishDate = parsedDate.UtcDateTime;
            }

            return new OnePaceRssItem
            {
                Title = markedTitle,
                Guid = guid,
                DownloadUrl = downloadUrl,
                InfoHash = infoHash,
                MagnetUri = magnet,
                Size = size,
                ArcName = arcName,
                ArcEpisode = arcEpisode,
                Chapters = chapters,
                Crc = crc,
                IsExtended = isExtended,
                IsOutdated = isOutdated,
                IsEpisode = isEpisode,
                PublishDate = publishDate
            };
        }

        private static IEnumerable<XElement> Children(XContainer container, string localName)
        {
            return container.Descendants().Where(e => e.Name.LocalName == localName);
        }

        private static IEnumerable<XElement> Children(XElement parent, string localName)
        {
            return parent.Elements().Where(e => e.Name.LocalName == localName);
        }

        private static XElement Child(XElement parent, string localName)
        {
            return parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);
        }

        private static XElement Child(XElement parent, string localName, XNamespace preferredNs)
        {
            if (parent == null)
            {
                return null;
            }

            return parent.Element(preferredNs + localName) ?? Child(parent, localName);
        }

        private static string Attr(XElement element, string localName)
        {
            if (element == null)
            {
                return null;
            }

            return (string)element.Attributes().FirstOrDefault(a => a.Name.LocalName == localName);
        }

        private static string NormalizeTitle(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return string.Empty;
            }

            var normalized = title.Replace('–', '-').Replace('—', '-');

            normalized = BracketCrcRegex.Replace(normalized, m => "[" + m.Groups["crc"].Value.ToUpperInvariant() + "]");
            return normalized;
        }

        private static string NormalizeChapters(string chapters)
        {
            if (string.IsNullOrWhiteSpace(chapters))
            {
                return string.Empty;
            }

            return chapters.Replace('–', '-').Replace('—', '-').Trim();
        }

        private static string ExtractChapters(string title)
        {
            var m = Regex.Match(title ?? string.Empty, @"\[One Pace\]\[(?<chapters>[^\]]+)\]");
            return m.Success ? NormalizeChapters(m.Groups["chapters"].Value) : string.Empty;
        }

        private static string ApplyMarkers(string title, bool isExtended, bool isOutdated)
        {
            var result = title ?? string.Empty;
            var needsExtended = isExtended || isOutdated;

            if (needsExtended && result.IndexOf("[Extended]", StringComparison.OrdinalIgnoreCase) < 0)
            {
                result += " [Extended]";
            }

            if (isOutdated && result.IndexOf("[Outdated]", StringComparison.OrdinalIgnoreCase) < 0)
            {
                result += " [Outdated]";
            }

            return result;
        }
    }
}

