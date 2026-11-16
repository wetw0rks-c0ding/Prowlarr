using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public class OnePaceTableDocument
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; }

        [JsonPropertyName("tableVersion")]
        public int TableVersion { get; set; }

        [JsonPropertyName("generatedAt")]
        public string GeneratedAt { get; set; }

        [JsonPropertyName("source")]
        public OnePaceTableSource Source { get; set; }

        [JsonPropertyName("canonicalUrl")]
        public string CanonicalUrl { get; set; }

        [JsonPropertyName("latestUrl")]
        public string LatestUrl { get; set; }

        [JsonPropertyName("reservedSeriesId")]
        public string ReservedSeriesId { get; set; }

        [JsonPropertyName("seriesTitle")]
        public string SeriesTitle { get; set; }

        [JsonPropertyName("arcs")]
        public List<OnePaceArc> Arcs { get; set; } = new();
    }

    public class OnePaceTableSource
    {
        [JsonPropertyName("ladyisatisRepo")]
        public string LadyisatisRepo { get; set; }

        [JsonPropertyName("ref")]
        public string Ref { get; set; }

        [JsonPropertyName("commit")]
        public string Commit { get; set; }

        [JsonPropertyName("statusVersion")]
        public int StatusVersion { get; set; }

        [JsonPropertyName("statusLastUpdate")]
        public string StatusLastUpdate { get; set; }
    }

    public class OnePaceArc
    {
        [JsonPropertyName("part")]
        public int? Part { get; set; }

        [JsonPropertyName("librarySeason")]
        public int LibrarySeason { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }

        [JsonPropertyName("originaltitle")]
        public string OriginalTitle { get; set; }

        [JsonPropertyName("aliases")]
        public List<string> Aliases { get; set; } = new();

        [JsonPropertyName("synthetic")]
        public bool Synthetic { get; set; }

        [JsonPropertyName("episodes")]
        public List<OnePaceEpisode> Episodes { get; set; } = new();
    }

    public class OnePaceEpisode
    {
        [JsonPropertyName("arcEpisode")]
        public int ArcEpisode { get; set; }

        [JsonPropertyName("librarySeason")]
        public int LibrarySeason { get; set; }

        [JsonPropertyName("part")]
        public int? Part { get; set; }

        [JsonPropertyName("mangaChapters")]
        public string MangaChapters { get; set; }

        [JsonPropertyName("datasetMangaChapters")]
        public string DatasetMangaChapters { get; set; }

        [JsonPropertyName("standardCrc32")]
        public string StandardCrc32 { get; set; }

        [JsonPropertyName("extendedCrc32")]
        public string ExtendedCrc32 { get; set; }

        [JsonPropertyName("crc32Variants")]
        public List<string> Crc32Variants { get; set; } = new();

        [JsonPropertyName("extendedCrc32Variants")]
        public List<string> ExtendedCrc32Variants { get; set; } = new();

        [JsonPropertyName("extended")]
        public bool Extended { get; set; }

        [JsonPropertyName("outdated")]
        public bool Outdated { get; set; }

        [JsonPropertyName("invariantTitle")]
        public string InvariantTitle { get; set; }

        [JsonPropertyName("sourceTitle")]
        public string SourceTitle { get; set; }

        [JsonPropertyName("onDisk")]
        public bool OnDisk { get; set; }

        [JsonPropertyName("batchChapters")]
        public List<OnePaceBatchChapter> BatchChapters { get; set; } = new();
    }

    public class OnePaceBatchChapter
    {
        [JsonPropertyName("chapters")]
        public string Chapters { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }
    }

    public class OnePaceResolvedEpisode
    {
        public int LibrarySeason { get; set; }
        public int? Part { get; set; }
        public int ArcEpisode { get; set; }
        public string Title { get; set; }
        public string ArcTitle { get; set; }
        public bool Extended { get; set; }
        public bool Outdated { get; set; }
        public string MangaChapters { get; set; }
        public string Crc32 { get; set; }
    }

    public class OnePaceRssItem
    {
        public string Title { get; set; }
        public string Guid { get; set; }
        public string DownloadUrl { get; set; }
        public string InfoHash { get; set; }
        public string MagnetUri { get; set; }
        public long Size { get; set; }
        public string ArcName { get; set; }
        public int ArcEpisode { get; set; }
        public string Chapters { get; set; }
        public string Crc { get; set; }
        public bool IsExtended { get; set; }
        public bool IsOutdated { get; set; }
        public bool IsEpisode { get; set; }
        public DateTime? PublishDate { get; set; }
    }
}
