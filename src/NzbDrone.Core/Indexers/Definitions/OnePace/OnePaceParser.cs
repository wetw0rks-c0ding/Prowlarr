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
        private static readonly Regex TitleRegex = new(@"\[One Pace\]\[(?<chapters>[^\]]+)\]\s*(?<arc>.+?)\s+(?<ep>\d+)\s*(?:\[.*?\])*\[(?<crc>[0-9A-Fa-f]{8})\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);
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
            var items = doc.Descendants("item");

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
                    var guid = (string)item.Element("guid") ?? "(unknown guid)";
                    var title = (string)item.Element("title") ?? "(unknown title)";
                    logger?.Warn(ex, "Skipping malformed One Pace RSS item {0} - {1}", guid, title);
                }
            }

            return result;
        }

        private static OnePaceRssItem ParseItem(XElement item)
        {
            var rawTitle = (string)item.Element("title") ?? string.Empty;
            var normalizedTitle = NormalizeTitle(rawTitle);

            var categories = item.Elements("category").Select(c => ((string)c ?? string.Empty).Trim()).ToList();
            var isExtended = categories.Any(c => string.Equals(c, "cut/extended", StringComparison.OrdinalIgnoreCase));
            var isOutdated = categories.Any(c => string.Equals(c, "outdated", StringComparison.OrdinalIgnoreCase));

            var markedTitle = ApplyMarkers(normalizedTitle, isExtended, isOutdated);

            var chapters = string.Empty;
            var arcName = string.Empty;
            var arcEpisode = 0;
            var crc = string.Empty;

            var match = TitleRegex.Match(normalizedTitle);
            if (match.Success)
            {
                chapters = NormalizeChapters(match.Groups["chapters"].Value);
                arcName = match.Groups["arc"].Value.Trim();
                int.TryParse(match.Groups["ep"].Value, out arcEpisode);
                crc = match.Groups["crc"].Value.ToUpperInvariant();
            }
            else
            {
                chapters = ExtractChapters(normalizedTitle);
                var crcMatch = BracketCrcRegex.Matches(normalizedTitle).Cast<Match>().LastOrDefault();
                if (crcMatch != null)
                {
                    crc = crcMatch.Groups["crc"].Value.ToUpperInvariant();
                }
            }

            var enclosure = item.Element("enclosure");
            long.TryParse((string)enclosure?.Attribute("length"), out var size);

            var downloadUrl = (string)enclosure?.Attribute("url") ?? (string)item.Element("link") ?? string.Empty;
            var infoHash = ((string)item.Element(TorrentNs + "infoHash") ?? string.Empty).Trim().ToUpperInvariant();
            var magnet = (string)item.Element(TorrentNs + "magnetURI") ?? string.Empty;
            var guid = (string)item.Element("guid") ?? string.Empty;
            DateTime? publishDate = null;
            var pubDateValue = (string)item.Element("pubDate");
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
                PublishDate = publishDate
            };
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

