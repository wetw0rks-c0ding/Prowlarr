using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    /// <summary>
    /// Replaces the enclosure (torrent-file) length with the real media length found inside a
    /// torrent's info dictionary. Only the releases passed in are considered - the whole feed is
    /// never walked. Failures never throw; the enclosure length is kept.
    /// </summary>
    public class OnePaceSizeResolver
    {
        public const int DefaultMaxConcurrency = 4;
        public static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(5);
        public static readonly TimeSpan DefaultGlobalBudget = TimeSpan.FromSeconds(10);

        private readonly IIndexerHttpClient _httpClient;
        private readonly IOnePaceSizeStore _store;
        private readonly Logger _logger;
        private readonly int _maxConcurrency;
        private readonly TimeSpan _requestTimeout;
        private readonly TimeSpan _budget;
        private readonly Func<DateTime> _now;

        public OnePaceSizeResolver(IIndexerHttpClient httpClient,
                                   IOnePaceSizeStore store,
                                   Logger logger,
                                   int maxConcurrency = DefaultMaxConcurrency,
                                   TimeSpan? requestTimeout = null,
                                   TimeSpan? budget = null,
                                   Func<DateTime> now = null)
        {
            _httpClient = httpClient;
            _store = store;
            _logger = logger;
            _maxConcurrency = Math.Max(1, maxConcurrency);
            _requestTimeout = requestTimeout ?? DefaultRequestTimeout;
            _budget = budget ?? DefaultGlobalBudget;
            _now = now ?? (() => DateTime.UtcNow);
        }

        public (int FromCache, int Fetched) Enrich(IList<ReleaseInfo> releases)
        {
            if (releases == null || releases.Count == 0 || _store == null)
            {
                return (0, 0);
            }

            var startedAt = _now();
            var fromCache = 0;
            var fetched = 0;
            var failed = 0;
            var pending = new List<TorrentInfo>();

            foreach (var release in releases)
            {
                if (release is not TorrentInfo torrent)
                {
                    continue;
                }

                var infoHash = NormalizeHash(torrent.InfoHash);
                if (string.IsNullOrEmpty(infoHash))
                {
                    continue;
                }

                if (_store.TryGet(infoHash, out var cachedSize) && cachedSize > 0)
                {
                    torrent.Size = cachedSize;
                    fromCache++;
                }
                else
                {
                    pending.Add(torrent);
                }
            }

            if (pending.Count > 0 && _httpClient != null)
            {
                using var throttle = new SemaphoreSlim(_maxConcurrency, _maxConcurrency);

                var tasks = pending.Select(torrent => Task.Run(() =>
                {
                    throttle.Wait();
                    try
                    {
                        // Global budget: once exhausted, remaining releases keep the enclosure length.
                        if (_now() - startedAt > _budget)
                        {
                            return;
                        }

                        if (TryFetchSize(torrent.DownloadUrl, out var size))
                        {
                            _store.Set(NormalizeHash(torrent.InfoHash), size);
                            torrent.Size = size;
                            Interlocked.Increment(ref fetched);
                        }
                        else
                        {
                            Interlocked.Increment(ref failed);
                        }
                    }
                    finally
                    {
                        throttle.Release();
                    }
                })).ToArray();

                Task.WaitAll(tasks);
            }

            if (failed > 0)
            {
                _logger?.Warn("One Pace: {0} torrent size fetches failed; those releases keep the enclosure length", failed);
            }

            _logger?.Info("One Pace release sizes: {0} resolved from cache, {1} fetched from torrent metadata", fromCache, fetched);

            return (fromCache, fetched);
        }

        private bool TryFetchSize(string downloadUrl, out long size)
        {
            size = 0;

            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                return false;
            }

            try
            {
                var request = new HttpRequestBuilder(downloadUrl).Build();
                request.RequestTimeout = _requestTimeout;

                var response = _httpClient.Execute(request);
                if (response == null || response.HasHttpError)
                {
                    return false;
                }

                var contentType = response.Headers?.ContentType;
                if (!string.IsNullOrWhiteSpace(contentType) && contentType.IndexOf("html", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }

                var data = response.ResponseData;
                if (data == null || data.Length == 0 || data[0] != (byte)'d')
                {
                    return false;
                }

                if (!OnePaceBencode.TryGetTotalSize(data, out size) || size <= 0)
                {
                    size = 0;
                    return false;
                }

                return true;
            }
            catch (Exception)
            {
                size = 0;
                return false;
            }
        }

        private static string NormalizeHash(string infoHash)
        {
            return string.IsNullOrWhiteSpace(infoHash) ? null : infoHash.Trim().ToLowerInvariant();
        }
    }
}
