using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Kruzic.GameSDK.Netcode
{
    // Netcode payloads to one peer as a byte stream: [4-byte length][bytes]..., cut into
    // numbered chunks that fit a room message. The relay is reliable and in order, so a
    // missing number means the relay dropped something (a reconnect) and the link is broken.
    internal sealed class Outbox
    {
        private readonly MemoryStream _pending = new MemoryStream();
        private int _read;
        private int _seq;

        public int Pending => (int)_pending.Length - _read;

        public void Add(ArraySegment<byte> payload)
        {
            var n = payload.Count;
            _pending.WriteByte((byte)n);
            _pending.WriteByte((byte)(n >> 8));
            _pending.WriteByte((byte)(n >> 16));
            _pending.WriteByte((byte)(n >> 24));
            _pending.Write(payload.Array, payload.Offset, n);
        }

        /// <summary>Up to maxBytes of the stream as "seq:base64".</summary>
        public string Take(int maxBytes)
        {
            var n = Math.Min(Pending, maxBytes);
            var chunk = (_seq++).ToString() + ":" + Convert.ToBase64String(_pending.GetBuffer(), _read, n);
            _read += n;
            if (_read == _pending.Length)
            {
                _pending.SetLength(0);
                _read = 0;
            }
            return chunk;
        }
    }

    internal sealed class Inbox
    {
        private byte[] _buf = new byte[1024];
        private int _len;
        private int _expected;

        /// <summary>Adds a chunk and returns the whole payloads it completes, or null on a gap.</summary>
        public List<byte[]> Add(int seq, byte[] data)
        {
            if (seq != _expected) return null;
            _expected++;
            if (_len + data.Length > _buf.Length) Array.Resize(ref _buf, Math.Max(_buf.Length * 2, _len + data.Length));
            Buffer.BlockCopy(data, 0, _buf, _len, data.Length);
            _len += data.Length;

            var frames = new List<byte[]>();
            var at = 0;
            while (_len - at >= 4)
            {
                var n = _buf[at] | _buf[at + 1] << 8 | _buf[at + 2] << 16 | _buf[at + 3] << 24;
                if (_len - at - 4 < n) break;
                var frame = new byte[n];
                Buffer.BlockCopy(_buf, at + 4, frame, 0, n);
                frames.Add(frame);
                at += 4 + n;
            }
            Buffer.BlockCopy(_buf, at, _buf, 0, _len - at);
            _len -= at;
            return frames;
        }
    }

    // One room message carries chunks for several peers: "id:seq:base64|id:seq:base64".
    // Base64 and the seq have no ':' or '|', so ids are read up to the second-to-last ':'.
    internal static class Wire
    {
        public static void Append(StringBuilder sb, string peerId, string chunk)
        {
            if (sb.Length > 0) sb.Append('|');
            sb.Append(peerId).Append(':').Append(chunk);
        }

        /// <summary>The chunk addressed to me, or false.</summary>
        public static bool Find(string packed, string me, out int seq, out byte[] data)
        {
            seq = 0;
            data = null;
            if (string.IsNullOrEmpty(packed)) return false;
            foreach (var entry in packed.Split('|'))
            {
                var b64At = entry.LastIndexOf(':');
                var seqAt = b64At > 0 ? entry.LastIndexOf(':', b64At - 1) : -1;
                if (seqAt < 0 || entry.Substring(0, seqAt) != me) continue;
                if (!int.TryParse(entry.Substring(seqAt + 1, b64At - seqAt - 1), out seq)) return false;
                try { data = Convert.FromBase64String(entry.Substring(b64At + 1)); }
                catch (FormatException) { return false; }
                return true;
            }
            return false;
        }

        /// <summary>Raw bytes that fit in budget characters of base64 after the "id:seq:" prefix.</summary>
        public static int BytesFor(int budget, string peerId) => Math.Max(0, (budget - peerId.Length - 16) / 4 * 3);
    }
}
