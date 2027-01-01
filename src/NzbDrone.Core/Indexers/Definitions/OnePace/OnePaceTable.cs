using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NLog;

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
        public int EpisodeCount => _episodes.Count;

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
            return Resolve(chapters, crc32, arcEpisode, arcTitle, null);
        }

        public OnePaceResolvedEpisode ResolveSyntheticByChapters(string chapters)
        {
            var normChapters = NormalizeChapters(chapters);
            if (string.IsNullOrEmpty(normChapters))
            {
                return null;
            }

            var candidates = _episodes.Where(e => e.Arc.Synthetic && e.ChaptersMatch(normChapters)).ToList();
            if (candidates.Count == 0)
            {
                return null;
            }

            var match = candidates.FirstOrDefault(c => !c.Episode.Extended) ?? candidates[0];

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
                Crc32 = match.SelectPreferredCrc(null)
            };
        }

        public OnePaceResolvedEpisode Resolve(string chapters, string crc32, int? arcEpisode, string arcTitle, Logger logger)
        {
            var normCrc = NormalizeCrc(crc32);
            var normChapters = NormalizeChapters(chapters);
            var normArc = NormalizeText(arcTitle);

            var hasCrc = !string.IsNullOrEmpty(normCrc);
            var hasArcEp = !string.IsNullOrEmpty(normArc) && arcEpisode.HasValue && arcEpisode.Value > 0;
            var hasChapters = !string.IsNullOrEmpty(normChapters);

            if (!hasCrc && !hasArcEp && !hasChapters)
            {
                return null;
            }

            var crcCandidates = hasCrc ? _episodes.Where(e => e.CrcMatches(normCrc)).ToList() : new List<IndexedEpisode>();
            var arcEpCandidates = hasArcEp ? _episodes.Where(e => e.ArcMatches(normArc) && e.Episode.ArcEpisode == arcEpisode.Value).ToList() : new List<IndexedEpisode>();
            var chapterCandidates = hasChapters ? _episodes.Where(e => e.ChaptersMatch(normChapters)).ToList() : new List<IndexedEpisode>();

            if (crcCandidates.Count > 0 && hasArcEp)
            {
                var refinedCrcCandidates = crcCandidates.Where(e => e.ArcMatches(normArc) && e.Episode.ArcEpisode == arcEpisode.Value).ToList();
                if (refinedCrcCandidates.Count > 0)
                {
                    crcCandidates = refinedCrcCandidates;
                }
            }

            List<IndexedEpisode> candidates;
            var matchedByCrc = crcCandidates.Count > 0;
            var matchedByArcEp = arcEpCandidates.Count > 0;

            if (matchedByCrc)
            {
                candidates = crcCandidates;
            }
            else if (matchedByArcEp)
            {
                candidates = arcEpCandidates;
            }
            else
            {
                return null;
            }

            if (matchedByArcEp && hasChapters)
            {
                var byArcEpAndChapters = arcEpCandidates.Where(e => e.ChaptersMatch(normChapters)).ToList();
                if (byArcEpAndChapters.Count > 0)
                {
                    candidates = matchedByCrc ? IntersectPreferLeft(candidates, byArcEpAndChapters) : byArcEpAndChapters;
                }
                else if (chapterCandidates.Count > 0)
                {
                    logger?.Debug("One Pace resolve: chapter match disagrees with arc+episode for '{0}' {1} (chapters {2}); preferring arc+episode", normArc, arcEpisode, normChapters);
                    if (!matchedByCrc)
                    {
                        candidates = arcEpCandidates;
                    }
                }
            }
            else if (hasChapters)
            {
                var byChapters = candidates.Where(e => e.ChaptersMatch(normChapters)).ToList();
                if (byChapters.Count > 0)
                {
                    candidates = byChapters;
                }
            }

            if (candidates.Count == 0)
            {
                return null;
            }

            var match = SelectBestCandidate(candidates, normCrc);
            if (match == null)
            {
                return null;
            }

            var resolvedCrc = match.SelectPreferredCrc(normCrc);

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
                Crc32 = resolvedCrc
            };
        }

        private static List<IndexedEpisode> IntersectPreferLeft(List<IndexedEpisode> left, List<IndexedEpisode> right)
        {
            var set = new HashSet<IndexedEpisode>(right);
            var intersection = left.Where(set.Contains).ToList();
            return intersection.Count > 0 ? intersection : left;
        }

        private static IndexedEpisode SelectBestCandidate(List<IndexedEpisode> candidates, string normCrc)
        {
            if (candidates.Count == 1)
            {
                return candidates[0];
            }

            if (!string.IsNullOrEmpty(normCrc))
            {
                var byExactStandard = candidates.FirstOrDefault(c => string.Equals(NormalizeCrc(c.Episode.StandardCrc32), normCrc, StringComparison.OrdinalIgnoreCase));
                if (byExactStandard != null)
                {
                    return byExactStandard;
                }
            }

            var nonExtended = candidates.FirstOrDefault(c => !c.Episode.Extended);
            return nonExtended ?? candidates[0];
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
                if (string.IsNullOrEmpty(crc))
                {
                    return false;
                }

                if (string.Equals(NormalizeCrc(Episode.StandardCrc32), crc, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(NormalizeCrc(Episode.ExtendedCrc32), crc, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (Episode.Crc32Variants != null && Episode.Crc32Variants.Any(v => string.Equals(NormalizeCrc(v), crc, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }

                if (Episode.ExtendedCrc32Variants != null && Episode.ExtendedCrc32Variants.Any(v => string.Equals(NormalizeCrc(v), crc, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }

                return false;
            }

            public string SelectPreferredCrc(string normCrc)
            {
                if (!string.IsNullOrEmpty(normCrc) && CrcMatches(normCrc))
                {
                    return normCrc;
                }

                if (!string.IsNullOrEmpty(Episode.StandardCrc32))
                {
                    return NormalizeCrc(Episode.StandardCrc32);
                }

                if (!string.IsNullOrEmpty(Episode.ExtendedCrc32))
                {
                    return NormalizeCrc(Episode.ExtendedCrc32);
                }

                if (Episode.Crc32Variants != null && Episode.Crc32Variants.Count > 0)
                {
                    return NormalizeCrc(Episode.Crc32Variants[0]);
                }

                if (Episode.ExtendedCrc32Variants != null && Episode.ExtendedCrc32Variants.Count > 0)
                {
                    return NormalizeCrc(Episode.ExtendedCrc32Variants[0]);
                }

                return null;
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
