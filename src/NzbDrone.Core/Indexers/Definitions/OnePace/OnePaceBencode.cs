using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    /// <summary>
    /// Minimal, defensive bencode reader. It only understands enough of the format to pull the
    /// total media length out of a .torrent's "info" dictionary; everything else is skipped by
    /// length so binary values (e.g. "pieces") cannot be mistaken for bencode tokens.
    /// </summary>
    public static class OnePaceBencode
    {
        public static bool TryGetTotalSize(byte[] data, out long size)
        {
            size = 0;

            if (data == null || data.Length == 0)
            {
                return false;
            }

            try
            {
                var parser = new Parser(data);
                if (parser.ParseValue(0) is not Dictionary<string, object> root)
                {
                    return false;
                }

                if (!root.TryGetValue("info", out var infoValue) || infoValue is not Dictionary<string, object> info)
                {
                    return false;
                }

                // Single-file torrent: info.length
                if (info.TryGetValue("length", out var lengthValue) && lengthValue is long singleLength)
                {
                    if (singleLength <= 0)
                    {
                        return false;
                    }

                    size = singleLength;
                    return true;
                }

                // Multi-file torrent: sum(info.files[].length)
                if (info.TryGetValue("files", out var filesValue) && filesValue is List<object> files)
                {
                    long total = 0;

                    foreach (var file in files)
                    {
                        if (file is not Dictionary<string, object> fileInfo ||
                            !fileInfo.TryGetValue("length", out var fileLengthValue) ||
                            fileLengthValue is not long fileLength ||
                            fileLength < 0)
                        {
                            return false;
                        }

                        total += fileLength;
                        if (total < 0)
                        {
                            return false;
                        }
                    }

                    if (total <= 0)
                    {
                        return false;
                    }

                    size = total;
                    return true;
                }

                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private sealed class Parser
        {
            private const int MaxDepth = 32;

            private readonly byte[] _data;
            private int _position;

            public Parser(byte[] data)
            {
                _data = data;
            }

            public object ParseValue(int depth)
            {
                if (depth > MaxDepth || _position >= _data.Length)
                {
                    throw new FormatException("Truncated bencode data");
                }

                var current = _data[_position];

                if (current == (byte)'i')
                {
                    return ParseInteger();
                }

                if (current == (byte)'l')
                {
                    return ParseList(depth);
                }

                if (current == (byte)'d')
                {
                    return ParseDictionary(depth);
                }

                if (current >= (byte)'0' && current <= (byte)'9')
                {
                    return ParseStringBytes();
                }

                throw new FormatException("Unexpected bencode token");
            }

            private long ParseInteger()
            {
                _position++; // 'i'
                var start = _position;

                while (_position < _data.Length && _data[_position] != (byte)'e')
                {
                    _position++;
                }

                if (_position >= _data.Length)
                {
                    throw new FormatException("Unterminated bencode integer");
                }

                var text = Encoding.ASCII.GetString(_data, start, _position - start);
                _position++; // 'e'

                if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
                {
                    throw new FormatException("Invalid bencode integer");
                }

                return value;
            }

            private byte[] ParseStringBytes()
            {
                var start = _position;

                while (_position < _data.Length && _data[_position] != (byte)':')
                {
                    _position++;
                }

                if (_position >= _data.Length)
                {
                    throw new FormatException("Unterminated bencode string length");
                }

                var lengthText = Encoding.ASCII.GetString(_data, start, _position - start);
                if (!long.TryParse(lengthText, NumberStyles.None, CultureInfo.InvariantCulture, out var length) ||
                    length < 0 || length > int.MaxValue || length > _data.Length - _position)
                {
                    throw new FormatException("Invalid bencode string length");
                }

                _position++; // ':'
                var bytes = new byte[(int)length];
                Buffer.BlockCopy(_data, (int)_position, bytes, 0, (int)length);
                _position += (int)length;

                return bytes;
            }

            private List<object> ParseList(int depth)
            {
                _position++; // 'l'
                var list = new List<object>();

                while (_position < _data.Length && _data[_position] != (byte)'e')
                {
                    list.Add(ParseValue(depth + 1));
                }

                if (_position >= _data.Length)
                {
                    throw new FormatException("Unterminated bencode list");
                }

                _position++; // 'e'
                return list;
            }

            private Dictionary<string, object> ParseDictionary(int depth)
            {
                _position++; // 'd'
                var dictionary = new Dictionary<string, object>(StringComparer.Ordinal);

                while (_position < _data.Length && _data[_position] != (byte)'e')
                {
                    var keyBytes = ParseStringBytes();
                    var key = Encoding.ASCII.GetString(keyBytes);
                    dictionary[key] = ParseValue(depth + 1);
                }

                if (_position >= _data.Length)
                {
                    throw new FormatException("Unterminated bencode dictionary");
                }

                _position++; // 'e'
                return dictionary;
            }
        }
    }
}
