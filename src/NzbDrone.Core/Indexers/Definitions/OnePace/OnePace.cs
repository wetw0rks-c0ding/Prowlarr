using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Exceptions;
using NzbDrone.Core.Indexers.Settings;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public class OnePace : TorrentIndexerBase<OnePaceSettings>
    {
        // RateLimit here is request spacing (HttpIndexerBase throttling), not RSS poll cadence.
        // RSS sync scheduling is controlled by Prowlarr's global RSS sync mechanism/config, not per-indexer.
        public override string Name => "One Pace";
        public override string[] IndexerUrls => new[] { "https://onepace.net/en/releases/rss.xml" };
        public override string Description => "One Pace official release feed indexed via canonical arc table";
        public override string Language => "en-US";
        public override Encoding Encoding => Encoding.UTF8;
        public override DownloadProtocol Protocol => DownloadProtocol.Torrent;
        public override IndexerPrivacy Privacy => IndexerPrivacy.Public;
        public override bool SupportsPagination => false;
        public override bool SupportsSearch => true;
        public override bool SupportsRss => true;
        public override TimeSpan RateLimit => TimeSpan.FromMinutes(15);
        public override IndexerCapabilities Capabilities => SetCapabilities();

        private static readonly TimeSpan TableCacheTtl = TimeSpan.FromMinutes(15);
        private readonly object _tableLock = new();
        private string _cachedTableUrl;
        private DateTime _tableFetchedAt;
        private OnePaceTable _cachedTable;
        private SearchCriteriaBase _currentSearchCriteria;

        public OnePace(IIndexerHttpClient httpClient,
                       IEventAggregator eventAggregator,
                       IIndexerStatusService indexerStatusService,
                       IConfigService configService,
                       Logger logger)
            : base(httpClient, eventAggregator, indexerStatusService, configService, logger)
        {
        }

        public override IIndexerRequestGenerator GetRequestGenerator()
        {
            return new OnePaceRequestGenerator(Settings);
        }

        public override IParseIndexerResponse GetParser()
        {
            var parser = new OnePaceResponseParser(Settings, _httpClient, GetCanonicalTable, _logger);
            parser.SetSearchCriteria(_currentSearchCriteria);
            return parser;
        }

        public override Task<IndexerPageableQueryResult> Fetch(BasicSearchCriteria searchCriteria)
        {
            _currentSearchCriteria = searchCriteria;
            return base.Fetch(searchCriteria);
        }

        public override Task<IndexerPageableQueryResult> Fetch(TvSearchCriteria searchCriteria)
        {
            _currentSearchCriteria = searchCriteria;
            return base.Fetch(searchCriteria);
        }

        public override Task<IndexerPageableQueryResult> Fetch(MovieSearchCriteria searchCriteria)
        {
            _currentSearchCriteria = searchCriteria;
            return base.Fetch(searchCriteria);
        }

        public override Task<IndexerPageableQueryResult> Fetch(MusicSearchCriteria searchCriteria)
        {
            _currentSearchCriteria = searchCriteria;
            return base.Fetch(searchCriteria);
        }

        public override Task<IndexerPageableQueryResult> Fetch(BookSearchCriteria searchCriteria)
        {
            _currentSearchCriteria = searchCriteria;
            return base.Fetch(searchCriteria);
        }

        private OnePaceTable GetCanonicalTable(string tableUrl)
        {
            lock (_tableLock)
            {
                if (_cachedTable != null &&
                    string.Equals(_cachedTableUrl, tableUrl, StringComparison.Ordinal) &&
                    DateTime.UtcNow - _tableFetchedAt < TableCacheTtl)
                {
                    return _cachedTable;
                }

                var tableRequest = new HttpRequestBuilder(tableUrl).Build();
                tableRequest.AllowAutoRedirect = false;

                var tableResponse = _httpClient.Execute(tableRequest);
                if (tableResponse.HasHttpError)
                {
                    throw new IndexerException(new IndexerResponse(new IndexerRequest(tableRequest), tableResponse), $"Failed to fetch One Pace canonical table from {tableUrl}. Status: {(int)tableResponse.StatusCode} {tableResponse.StatusCode}");
                }

                var table = OnePaceTable.Parse(tableResponse.Content);

                _cachedTableUrl = tableUrl;
                _tableFetchedAt = DateTime.UtcNow;
                _cachedTable = table;

                return table;
            }
        }

        private IndexerCapabilities SetCapabilities()
        {
            var caps = new IndexerCapabilities
            {
                TvSearchParams = new List<TvSearchParam>
                {
                    TvSearchParam.Q, TvSearchParam.Season, TvSearchParam.Ep, TvSearchParam.TvdbId
                },
                MovieSearchParams = new List<MovieSearchParam>(),
                MusicSearchParams = new List<MusicSearchParam>(),
                BookSearchParams = new List<BookSearchParam>()
            };

            caps.Categories.AddCategoryMapping("tv", NewznabStandardCategory.TV, "TV");
            caps.Categories.AddCategoryMapping("anime", NewznabStandardCategory.TVAnime, "Anime");

            return caps;
        }
    }

    public class OnePaceRequestGenerator : IIndexerRequestGenerator
    {
        private readonly OnePaceSettings _settings;

        public OnePaceRequestGenerator(OnePaceSettings settings)
        {
            _settings = settings;
        }

        public IndexerPageableRequestChain GetSearchRequests(MovieSearchCriteria searchCriteria) => new IndexerPageableRequestChain();
        public IndexerPageableRequestChain GetSearchRequests(MusicSearchCriteria searchCriteria) => new IndexerPageableRequestChain();
        public IndexerPageableRequestChain GetSearchRequests(BookSearchCriteria searchCriteria) => new IndexerPageableRequestChain();

        public IndexerPageableRequestChain GetSearchRequests(TvSearchCriteria searchCriteria)
        {
            var pageableRequests = new IndexerPageableRequestChain();
            pageableRequests.Add(GetPagedRequests());
            return pageableRequests;
        }

        public IndexerPageableRequestChain GetSearchRequests(BasicSearchCriteria searchCriteria)
        {
            var pageableRequests = new IndexerPageableRequestChain();
            pageableRequests.Add(GetPagedRequests());
            return pageableRequests;
        }

        private IEnumerable<IndexerRequest> GetPagedRequests()
        {
            yield return new IndexerRequest(_settings.BaseUrl, HttpAccept.Rss);
        }

        public Func<IDictionary<string, string>> GetCookies { get; set; }
        public Action<IDictionary<string, string>, DateTime?> CookiesUpdater { get; set; }
    }

    public class OnePaceResponseParser : IParseIndexerResponse
    {
        private readonly OnePaceSettings _settings;
        private readonly IIndexerHttpClient _httpClient;
        private readonly Func<string, OnePaceTable> _tableProvider;
        private readonly Logger _logger;
        private SearchCriteriaBase _searchCriteria;

        public OnePaceResponseParser(OnePaceSettings settings, IIndexerHttpClient httpClient, Func<string, OnePaceTable> tableProvider = null, Logger logger = null)
        {
            _settings = settings;
            _httpClient = httpClient;
            _tableProvider = tableProvider;
            _logger = logger;
        }

        public void SetSearchCriteria(SearchCriteriaBase searchCriteria)
        {
            _searchCriteria = searchCriteria;
        }

        public IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse)
        {
            var table = GetTable();
            var releases = OnePaceReleaseBuilder.Build(indexerResponse.Content, table, _logger);
            return FilterReleases(releases);
        }

        private OnePaceTable GetTable()
        {
            var tableUrl = string.IsNullOrWhiteSpace(_settings.CanonicalTableUrl)
                ? "https://piracyhub.win/onepace/onepace-arcs.v1.json"
                : _settings.CanonicalTableUrl;

            if (_tableProvider != null)
            {
                return _tableProvider(tableUrl);
            }

            var tableRequest = new HttpRequestBuilder(tableUrl).Build();
            tableRequest.AllowAutoRedirect = false;
            var tableResponse = _httpClient.Execute(tableRequest);
            if (tableResponse.HasHttpError)
            {
                throw new IndexerException(new IndexerResponse(new IndexerRequest(tableRequest), tableResponse), $"Failed to fetch One Pace canonical table from {tableUrl}. Status: {(int)tableResponse.StatusCode} {tableResponse.StatusCode}");
            }

            return OnePaceTable.Parse(tableResponse.Content);
        }

        private IList<ReleaseInfo> FilterReleases(IList<ReleaseInfo> releases)
        {
            if (_searchCriteria == null)
            {
                return releases;
            }

            IEnumerable<ReleaseInfo> filtered = releases;

            if (_searchCriteria is TvSearchCriteria tv)
            {
                if (tv.TvdbId.HasValue && tv.TvdbId.Value != 9000000)
                {
                    return Array.Empty<ReleaseInfo>();
                }

                if (tv.Season.HasValue)
                {
                    var seasonToken = $"S{tv.Season.Value:00}";
                    filtered = filtered.Where(r => r.Title != null && r.Title.IndexOf(seasonToken, StringComparison.OrdinalIgnoreCase) >= 0);
                }

                if (!string.IsNullOrWhiteSpace(tv.Episode))
                {
                    if (int.TryParse(tv.Episode, out var epNum))
                    {
                        var epToken = tv.Season.HasValue
                            ? $"S{tv.Season.Value:00}E{epNum:00}"
                            : $"E{epNum:00}";
                        var epPattern = $"(?<!\\d){Regex.Escape(epToken)}(?!\\d)";
                        filtered = filtered.Where(r => r.Title != null && Regex.IsMatch(r.Title, epPattern, RegexOptions.IgnoreCase));
                    }
                }

                var query = tv.SanitizedTvSearchString ?? tv.SanitizedSearchTerm;
                if (!string.IsNullOrWhiteSpace(query))
                {
                    filtered = filtered.Where(r => r.Title != null && r.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                }
            }
            else if (_searchCriteria is BasicSearchCriteria basic)
            {
                var query = basic.SanitizedSearchTerm;
                if (!string.IsNullOrWhiteSpace(query))
                {
                    filtered = filtered.Where(r => r.Title != null && r.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                }
            }

            return filtered.ToList();
        }

        public Action<IDictionary<string, string>, DateTime?> CookiesUpdater { get; set; }
    }
}
