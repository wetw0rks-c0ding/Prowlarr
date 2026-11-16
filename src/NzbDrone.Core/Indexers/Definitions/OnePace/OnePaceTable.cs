using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public class OnePaceTable
    {
        private readonly OnePaceTableDocument _document;
        private readonly List<IndexedEpisode> _episodes;

        public string ReservedSeriesId => _document.ReservedSeriesId;
        public OnePaceTableSource Source => _document.Source;
        public int TableVersion => _document.TableVersion;
        public string CanonicalUrl => _document.CanonicalUrl;
        public string LatestUrl => _document.LatestUrl;
        public IReadOnlyList<OnePaceArc> Arcs => _document.Arcs;

        private OnePaceTable(OnePaceTableDocument document)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            _episodes = BuildIndex(document);
        }

        public static OnePaceTable Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("Canonical table JSON is required", nameof(json));
            }

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            var document = JsonSerializer.Deserialize<OnePaceTableDocument>(json, options);
            if (document == null)
            {
                throw new ArgumentException("Canonical table JSON could not be parsed", nameof(json));
            }

            return new OnePaceTable(document);
        }

        public OnePaceResolvedEpisode Resolve(string chapters = null, string crc32 = null, int? arcEpisode = null, string arcTitle = null)
        {
            var normCrc = NormalizeCrc(crc32);
            var normChapters = NormalizeChapters(chapters);
            var normArc = NormalizeText(arcTitle);

            if (string.IsNullOrEmpty(normCrc) && string.IsNullOrEmpty(normChapters))
            {
                return null;
            }

            IEnumerable<IndexedEpisode> candidates = _episodes;
            var crcMatched = false;
            var chaptersMatched = false;

            if (!string.IsNullOrEmpty(normCrc))
            {
                var byCrc = candidates.Where(e => e.CrcMatches(normCrc)).ToList();
                if (byCrc.Count > 0)
                {
                    candidates = byCrc;
                    crcMatched = true;
                }
            }

            if (!string.IsNullOrEmpty(normArc))
            {
                var byArc = candidates.Where(e => e.ArcMatches(normArc)).ToList();
                if (byArc.Count > 0)
                {
                    candidates = byArc;
                }
            }

            if (arcEpisode.HasValue)
            {
                var byEpisode = candidates.Where(e => e.Episode.ArcEpisode == arcEpisode.Value).ToList();
                if (byEpisode.Count > 0)
                {
                    candidates = byEpisode;
                }
            }

            if (!string.IsNullOrEmpty(normChapters))
            {
                var byChapters = candidates.Where(e => e.ChaptersMatch(normChapters)).ToList();
                if (byChapters.Count > 0)
                {
                    candidates = byChapters;
                    chaptersMatched = true;
                }
            }

            if (!crcMatched && !chaptersMatched)
            {
                return null;
            }

            var match = candidates.FirstOrDefault();
            if (match == null)
            {
                return null;
            }

            return new OnePaceResolvedEpisode
            {
                LibrarySeason = match.Episode.LibrarySeason != 0 ? match.Episode.LibrarySeason : match.Arc.LibrarySeason,
                Part = match.Episode.Part ?? match.Arc.Part,
                ArcEpisode = match.Episode.ArcEpisode,
                Title = match.Arc.Title,
                ArcTitle = match.Arc.Title,
                Extended = match.Episode.Extended,
                Outdated = match.Episode.Outdated,
                MangaChapters = match.Episode.MangaChapters,
                Crc32 = !string.IsNullOrEmpty(match.Episode.StandardCrc32) ? match.Episode.StandardCrc32 : match.Episode.ExtendedCrc32
            };
        }

        private static List<IndexedEpisode> BuildIndex(OnePaceTableDocument document)
        {
            var list = new List<IndexedEpisode>();
            if (document.Arcs == null)
            {
                return list;
            }

            foreach (var arc in document.Arcs)
            {
                if (arc.Episodes == null)
                {
                    continue;
                }

                foreach (var ep in arc.Episodes)
                {
                    list.Add(new IndexedEpisode(arc, ep));
                }
            }

            return list;
        }

        private static string NormalizeCrc(string crc)
        {
            if (string.IsNullOrWhiteSpace(crc))
            {
                return null;
            }

            var v = crc.Trim().Trim('[', ']').ToUpperInvariant();
            return v.Length == 0 ? null : v;
        }

        private static string NormalizeChapters(string chapters)
        {
            if (string.IsNullOrWhiteSpace(chapters))
            {
                return null;
            }

            var v = chapters.Trim();
            return v.Length == 0 ? null : v;
        }

        private static string NormalizeText(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return value.Trim();
        }

        private sealed class IndexedEpisode
        {
            public OnePaceArc Arc { get; }
            public OnePaceEpisode Episode { get; }

            public IndexedEpisode(OnePaceArc arc, OnePaceEpisode episode)
            {
                Arc = arc;
                Episode = episode;
            }

            public bool CrcMatches(string crc)
            {
                return string.Equals(NormalizeCrc(Episode.StandardCrc32), crc, StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(NormalizeCrc(Episode.ExtendedCrc32), crc, StringComparison.OrdinalIgnoreCase);
            }

            public bool ChaptersMatch(string chapters)
            {
                return string.Equals(NormalizeChapters(Episode.MangaChapters), chapters, StringComparison.OrdinalIgnoreCase);
            }

            public bool ArcMatches(string arcTitle)
            {
                if (string.Equals(Arc.Title, arcTitle, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Arc.OriginalTitle, arcTitle, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (Arc.Aliases == null)
                {
                    return false;
                }

                return Arc.Aliases.Any(a => string.Equals(a, arcTitle, StringComparison.OrdinalIgnoreCase));
            }
        }
    }
}
