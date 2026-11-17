using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NLog;
using NzbDrone.Common.EnvironmentInfo;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public interface IOnePaceSizeStore
    {
        bool TryGet(string infoHash, out long size);

        void Set(string infoHash, long size);
    }

    /// <summary>
    /// Persistent infohash -&gt; media-size cache. Instances for the same path are shared so the
    /// transient One Pace indexer still benefits from sizes resolved by an earlier search.
    /// A missing or corrupt file simply starts an empty cache (logged once).
    /// </summary>
    public class OnePaceFileSizeStore : IOnePaceSizeStore
    {
        public const string CacheFileName = "onepace-torrent-sizes.json";
        private const int CurrentSchemaVersion = 1;

        private static readonly object StoresLock = new();
        private static readonly Dictionary<string, OnePaceFileSizeStore> Stores = new();

        private readonly object _lock = new();
        private readonly string _path;
        private readonly Logger _logger;
        private readonly Dictionary<string, long> _sizes;
        private bool _corruptLogged;

        private OnePaceFileSizeStore(string path, Logger logger)
        {
            _path = path;
            _logger = logger;
            _sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

            Load();
        }

        public static OnePaceFileSizeStore For(IAppFolderInfo appFolderInfo, Logger logger)
        {
            var folder = appFolderInfo?.AppDataFolder;
            if (string.IsNullOrWhiteSpace(folder))
            {
                folder = Path.GetTempPath();
            }

            return ForPath(Path.Combine(folder, CacheFileName), logger);
        }

        public static OnePaceFileSizeStore ForPath(string path, Logger logger)
        {
            lock (StoresLock)
            {
                if (!Stores.TryGetValue(path, out var store))
                {
                    store = new OnePaceFileSizeStore(path, logger);
                    Stores[path] = store;
                }

                return store;
            }
        }

        public bool TryGet(string infoHash, out long size)
        {
            lock (_lock)
            {
                return _sizes.TryGetValue(infoHash, out size);
            }
        }

        public void Set(string infoHash, long size)
        {
            if (string.IsNullOrWhiteSpace(infoHash) || size <= 0)
            {
                return;
            }

            lock (_lock)
            {
                _sizes[infoHash] = size;
                Persist();
            }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_path))
                {
                    return;
                }

                using var document = JsonDocument.Parse(File.ReadAllText(_path));
                var root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("schemaVersion", out var schema) ||
                    !schema.TryGetInt32(out var version) ||
                    version != CurrentSchemaVersion)
                {
                    LogCorrupt("unsupported schema version");
                    return;
                }

                if (!root.TryGetProperty("sizes", out var sizesElement) || sizesElement.ValueKind != JsonValueKind.Object)
                {
                    LogCorrupt("missing sizes object");
                    return;
                }

                foreach (var property in sizesElement.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.Number &&
                        property.Value.TryGetInt64(out var value) &&
                        value > 0)
                    {
                        _sizes[property.Name] = value;
                    }
                }
            }
            catch (Exception ex)
            {
                LogCorrupt(ex.Message);
            }
        }

        private void Persist()
        {
            try
            {
                var folder = Path.GetDirectoryName(_path);
                if (!string.IsNullOrWhiteSpace(folder) && !Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                var temporaryPath = _path + ".tmp";

                using (var stream = new MemoryStream())
                {
                    using (var writer = new Utf8JsonWriter(stream))
                    {
                        writer.WriteStartObject();
                        writer.WriteNumber("schemaVersion", CurrentSchemaVersion);
                        writer.WriteStartObject("sizes");
                        foreach (var pair in _sizes)
                        {
                            writer.WriteNumber(pair.Key, pair.Value);
                        }

                        writer.WriteEndObject();
                        writer.WriteEndObject();
                    }

                    File.WriteAllBytes(temporaryPath, stream.ToArray());
                }

                File.Move(temporaryPath, _path, true);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "One Pace torrent size cache could not be written to {0}", _path);
            }
        }

        private void LogCorrupt(string reason)
        {
            if (_corruptLogged)
            {
                return;
            }

            _corruptLogged = true;
            _logger?.Warn("One Pace torrent size cache at {0} was unreadable ({1}); starting empty", _path, reason);
        }
    }
}
