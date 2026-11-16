using System;
using System.Collections.Generic;
using System.Text;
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
        public override string Name => "One Pace";
        public override string[] IndexerUrls => new[] { "https://onepace.net/" };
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
            return new OnePaceResponseParser(Settings, _httpClient);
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
            var feedUrl = string.IsNullOrWhiteSpace(_settings.FeedUrl) ? _settings.BaseUrl : _settings.FeedUrl;
            yield return new IndexerRequest(feedUrl, HttpAccept.Rss);
        }

        public Func<IDictionary<string, string>> GetCookies { get; set; }
        public Action<IDictionary<string, string>, DateTime?> CookiesUpdater { get; set; }
    }

    public class OnePaceResponseParser : IParseIndexerResponse
    {
        private readonly OnePaceSettings _settings;
        private readonly IIndexerHttpClient _httpClient;

        public OnePaceResponseParser(OnePaceSettings settings, IIndexerHttpClient httpClient)
        {
            _settings = settings;
            _httpClient = httpClient;
        }

        public IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse)
        {
            var tableUrl = string.IsNullOrWhiteSpace(_settings.CanonicalTableUrl)
                ? "https://piracyhub.win/onepace/onepace-arcs.v1.json"
                : _settings.CanonicalTableUrl;

            var tableRequest = new HttpRequestBuilder(tableUrl).Build();
            tableRequest.AllowAutoRedirect = true;
            var tableResponse = _httpClient.Execute(tableRequest);
            var tableJson = tableResponse.Content;

            return OnePaceReleaseBuilder.Build(indexerResponse.Content, tableJson);
        }

        public Action<IDictionary<string, string>, DateTime?> CookiesUpdater { get; set; }
    }
}
