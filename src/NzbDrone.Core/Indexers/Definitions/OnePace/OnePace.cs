using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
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
        //
        // It is enforced by HttpClient as a BLOCKING wait keyed on the upstream host, so a large
        // value makes every caller (Sonarr episode/season searches included) sleep until the window
        // opens. Requests are few anyway because the parsed feed is cached (see ReleasesCacheTtl):
        // a 15 second spacing bounds the worst-case wait for a cache miss without letting a burst
        // of episode searches hit onepace.net twice in quick succession.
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
        public override TimeSpan RateLimit => TimeSpan.FromSeconds(15);
        public override IndexerCapabilities Capabilities => SetCapabilities();

        private static readonly TimeSpan TableCacheTtl = TimeSpan.FromMinutes(15);

        // The whole feed is one 1.9 MB request and Sonarr asks for it once per episode or season, so
        // parse it once and serve every search in this window from memory. Without this a series
        // search would re-download the feed 140+ times.
        private static readonly TimeSpan ReleasesCacheTtl = TimeSpan.FromMinutes(10);

        // Providers are resolved transiently (DryIoc AutoAddServices registers concrete types as
        // Transient), so a new OnePace object is created for every search. Caches therefore have to
        // be static, keyed on the settings that produced them.
        private static readonly object TableLock = new();
        private static readonly object ReleasesLock = new();
        private static string _cachedTableUrl;
        private static DateTime _tableFetchedAt;
        private static OnePaceTable _cachedTable;
        private const int ExpectedTableVersion = 2;
        private static bool _tableVersionMismatchWarned;
        private static string _cachedReleasesKey;
        private static IList<ReleaseInfo> _cachedReleases;
        private static DateTime _releasesFetchedAt;
        private SearchCriteriaBase _currentSearchCriteria;
        private readonly OnePaceSizeResolver _sizeResolver;

        public OnePace(IIndexerHttpClient httpClient,
                       IEventAggregator eventAggregator,
                       IIndexerStatusService indexerStatusService,
                       IConfigService configService,
                       IAppFolderInfo appFolderInfo,
                       Logger logger)
            : base(httpClient, eventAggregator, indexerStatusService, configService, logger)
        {
            var sizeStore = OnePaceFileSizeStore.For(appFolderInfo, logger);
            _sizeResolver = new OnePaceSizeResolver(httpClient, sizeStore, logger);
        }

        public override IIndexerRequestGenerator GetRequestGenerator()
        {
            return new OnePaceRequestGenerator(Settings);
        }

        public override IParseIndexerResponse GetParser()
        {
            var parser = new OnePaceResponseParser(Settings, _httpClient, GetCanonicalTable, _logger, CacheReleases, _sizeResolver);
            parser.SetSearchCriteria(_currentSearchCriteria);
            return parser;
        }

        public override Task<IndexerPageableQueryResult> Fetch(BasicSearchCriteria searchCriteria)
        {
            _currentSearchCriteria = searchCriteria;
            var cached = GetCachedReleases();
            if (cached != null && searchCriteria.Offset is not > 0)
            {
                return Task.FromResult(OnePaceResponseParser.FromCachedReleases(cached, searchCriteria, _sizeResolver));
            }

            return base.Fetch(searchCriteria);
        }

        public override Task<IndexerPageableQueryResult> Fetch(TvSearchCriteria searchCriteria)
        {
            _currentSearchCriteria = searchCriteria;
            var cached = GetCachedReleases();
            if (cached != null && searchCriteria.Offset is not > 0)
            {
                return Task.FromResult(OnePaceResponseParser.FromCachedReleases(cached, searchCriteria, _sizeResolver));
            }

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

        private IList<ReleaseInfo> GetCachedReleases()
        {
            lock (ReleasesLock)
            {
                if (_cachedReleases != null &&
                    string.Equals(_cachedReleasesKey, ReleasesCacheKey(), StringComparison.Ordinal) &&
                    DateTime.UtcNow - _releasesFetchedAt < ReleasesCacheTtl)
                {
                    return _cachedReleases;
                }

                return null;
            }
        }

        private void CacheReleases(IList<ReleaseInfo> releases)
        {
            lock (ReleasesLock)
            {
                _cachedReleasesKey = ReleasesCacheKey();
                _cachedReleases = releases;
                _releasesFetchedAt = DateTime.UtcNow;
            }
        }

        private string ReleasesCacheKey()
        {
            return $"{Settings?.BaseUrl}|{Settings?.CanonicalTableUrl}";
        }

        private OnePaceTable GetCanonicalTable(string tableUrl)
        {
            lock (TableLock)
            {
                if (_cachedTable != null &&
                    string.Equals(_cachedTableUrl, tableUrl, StringComparison.Ordinal) &&
                    DateTime.UtcNow - _tableFetchedAt < TableCacheTtl)
                {
                    _logger.Debug("One Pace canonical table v{0} served from cache", _cachedTable.TableVersion);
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

                if (table.TableVersion != ExpectedTableVersion && !_tableVersionMismatchWarned)
                {
                    _logger.Warn("One Pace canonical table v{0} differs from expected v2; mapping may be incorrect", table.TableVersion);
                    _tableVersionMismatchWarned = true;
                }

                _logger.Info("One Pace canonical table v{0} loaded ({1} arcs, {2} episodes) from {3}", table.TableVersion, table.Arcs?.Count ?? 0, table.EpisodeCount, tableUrl);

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
        private readonly Action<IList<ReleaseInfo>> _onBuilt;
        private readonly OnePaceSizeResolver _sizeResolver;
        private readonly Logger _logger;
        private SearchCriteriaBase _searchCriteria;

        public OnePaceResponseParser(OnePaceSettings settings, IIndexerHttpClient httpClient, Func<string, OnePaceTable> tableProvider = null, Logger logger = null, Action<IList<ReleaseInfo>> onBuilt = null, OnePaceSizeResolver sizeResolver = null)
        {
            _settings = settings;
            _httpClient = httpClient;
            _tableProvider = tableProvider;
            _logger = logger;
            _onBuilt = onBuilt;
            _sizeResolver = sizeResolver;
        }

        public void SetSearchCriteria(SearchCriteriaBase searchCriteria)
        {
            _searchCriteria = searchCriteria;
        }

        public IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse)
        {
            var table = GetTable();
            var releases = OnePaceReleaseBuilder.Build(indexerResponse.Content, table, _logger);
            _onBuilt?.Invoke(releases);

            var filtered = FilterReleases(releases, _searchCriteria);
            _sizeResolver?.Enrich(filtered);
            return filtered;
        }

        /// <summary>
        /// Serves a search from an already-built release list (the feed and table were fetched
        /// once and cached) without re-downloading the feed. Sizes come from the persistent
        /// size cache, so a warm cache issues no torrent requests either.
        /// </summary>
        public static IndexerPageableQueryResult FromCachedReleases(IList<ReleaseInfo> releases, SearchCriteriaBase searchCriteria, OnePaceSizeResolver sizeResolver = null)
        {
            var filtered = FilterReleases(releases, searchCriteria);
            sizeResolver?.Enrich(filtered);

            return new IndexerPageableQueryResult
            {
                Releases = filtered
            };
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
            return FilterReleases(releases, _searchCriteria);
        }

        private static IList<ReleaseInfo> FilterReleases(IList<ReleaseInfo> releases, SearchCriteriaBase searchCriteria)
        {
            if (searchCriteria == null)
            {
                return releases;
            }

            IEnumerable<ReleaseInfo> filtered = releases;

            if (searchCriteria is TvSearchCriteria tv)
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

                // Sonarr always sends the series title as `q` for the reserved synthetic series,
                // but SanitizedTvSearchString also appends the SxxEyy token, which never appears
                // verbatim in One Pace release titles. Season/episode filtering above is the
                // authoritative match for this synthetic series, so skip the free-text filter.
                if (tv.TvdbId != 9000000)
                {
                    var query = tv.SanitizedTvSearchString ?? tv.SanitizedSearchTerm;
                    if (!string.IsNullOrWhiteSpace(query))
                    {
                        filtered = filtered.Where(r => r.Title != null && r.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                    }
                }
            }
            else if (searchCriteria is BasicSearchCriteria basic)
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
