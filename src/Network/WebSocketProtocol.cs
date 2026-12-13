using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LanCast.Network
{
    public enum WsOpcode : byte
    {
        Continuation = 0x0,
        Text = 0x1,
        Binary = 0x2,
        Close = 0x8,
        Ping = 0x9,
        Pong = 0xA
    }

    public class WsFrame
    {
        public WsOpcode Opcode { get; set; }
        public byte[] Payload { get; set; }
    }

    // Zero-dependency RFC 6455 WebSocket framer & ultra-compact binary video/audio/input packet helpers
    public static class WebSocketProtocol
    {
        private const string WsMagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

        // Server -> Client binary packet types
        public const byte PacketTypeVideo = 0x01;
        public const byte PacketTypeAudio = 0x02;
        public const byte PacketTypeVideoDelta = 0x06; // Dirty-tile delta update: [0x06, mon, wLo, wHi, hLo, hHi, cntLo, cntHi, tiles...]

        // Client -> Server ultra-low-latency binary input packet types
        public const byte PacketTypeMouseMove = 0x03;  // 5 bytes: [0x03, xLo, xHi, yLo, yHi]
        public const byte PacketTypeMouseEvent = 0x04; // 9 bytes: [0x04, action, btn, xLo, xHi, yLo, yHi, deltaLo, deltaHi]
        public const byte PacketTypeKeyEvent = 0x05;   // 4 bytes: [0x05, down, vkLo, vkHi]

        public const byte MouseActionDown = 1;
        public const byte MouseActionUp = 2;
        public const byte MouseActionWheel = 3;
        public const byte MouseActionHWheel = 4;

        public const byte MouseButtonLeft = 0;
        public const byte MouseButtonRight = 1;
        public const byte MouseButtonMiddle = 2;

        // Fast cached PRNG for RFC 6455 client masking keys (avoids CryptoAPI syscall per mouse move)
        private static readonly object _maskRngLock = new object();
        private static readonly Random _maskRng = CreateSeededRandom();

        private static Random CreateSeededRandom()
        {
            byte[] seedBytes = new byte[4];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(seedBytes);
            }
            return new Random(BitConverter.ToInt32(seedBytes, 0));
        }

        private static void FillMaskKeyFast(byte[] dst, int offset)
        {
            int v;
            lock (_maskRngLock)
            {
                v = _maskRng.Next();
            }
            dst[offset] = (byte)(v & 0xFF);
            dst[offset + 1] = (byte)((v >> 8) & 0xFF);
            dst[offset + 2] = (byte)((v >> 16) & 0xFF);
            dst[offset + 3] = (byte)(((v >> 24) & 0xFF) ^ 0xA5);
        }

        public static string ComputeAcceptKey(string secWebSocketKey)
        {
            string combined = secWebSocketKey.Trim() + WsMagicGuid;
            using (SHA1 sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(Encoding.ASCII.GetBytes(combined));
                return Convert.ToBase64String(hash);
            }
        }

        public static byte[] BuildVideoPacket(byte monitorIndex, int width, int height, long timestampMs, byte[] jpegBytes)
        {
            int len = 14 + jpegBytes.Length;
            byte[] buf = new byte[len];
            buf[0] = PacketTypeVideo;
            buf[1] = monitorIndex;
            buf[2] = (byte)(width & 0xFF);
            buf[3] = (byte)((width >> 8) & 0xFF);
            buf[4] = (byte)(height & 0xFF);
            buf[5] = (byte)((height >> 8) & 0xFF);
            for (int i = 0; i < 8; i++)
            {
                buf[6 + i] = (byte)((timestampMs >> (i * 8)) & 0xFF);
            }
            Buffer.BlockCopy(jpegBytes, 0, buf, 14, jpegBytes.Length);
            return buf;
        }

        public static byte[] BuildVideoDeltaPacket(byte monitorIndex, int width, int height, System.Collections.Generic.List<LanCast.Core.VideoTile> tiles)
        {
            int totalLen = 8;
            for (int i = 0; i < tiles.Count; i++)
            {
                totalLen += 12 + tiles[i].JpegBytes.Length;
            }
            byte[] buf = new byte[totalLen];
            buf[0] = PacketTypeVideoDelta;
            buf[1] = monitorIndex;
            buf[2] = (byte)(width & 0xFF);
            buf[3] = (byte)((width >> 8) & 0xFF);
            buf[4] = (byte)(height & 0xFF);
            buf[5] = (byte)((height >> 8) & 0xFF);
            int cnt = tiles.Count;
            buf[6] = (byte)(cnt & 0xFF);
            buf[7] = (byte)((cnt >> 8) & 0xFF);
            int pos = 8;
            for (int i = 0; i < cnt; i++)
            {
                LanCast.Core.VideoTile t = tiles[i];
                buf[pos++] = (byte)(t.X & 0xFF);
                buf[pos++] = (byte)((t.X >> 8) & 0xFF);
                buf[pos++] = (byte)(t.Y & 0xFF);
                buf[pos++] = (byte)((t.Y >> 8) & 0xFF);
                buf[pos++] = (byte)(t.Width & 0xFF);
                buf[pos++] = (byte)((t.Width >> 8) & 0xFF);
                buf[pos++] = (byte)(t.Height & 0xFF);
                buf[pos++] = (byte)((t.Height >> 8) & 0xFF);
                int jlen = t.JpegBytes.Length;
                buf[pos++] = (byte)(jlen & 0xFF);
                buf[pos++] = (byte)((jlen >> 8) & 0xFF);
                buf[pos++] = (byte)((jlen >> 16) & 0xFF);
                buf[pos++] = (byte)((jlen >> 24) & 0xFF);
                Buffer.BlockCopy(t.JpegBytes, 0, buf, pos, jlen);
                pos += jlen;
            }
            return buf;
        }

        public static byte[] BuildAudioPacket(int sampleRate, byte channels, byte bitsPerSample, byte[] pcmBytes)
        {
            int len = 7 + pcmBytes.Length;
            byte[] buf = new byte[len];
            buf[0] = PacketTypeAudio;
            buf[1] = (byte)(sampleRate & 0xFF);
            buf[2] = (byte)((sampleRate >> 8) & 0xFF);
            buf[3] = (byte)((sampleRate >> 16) & 0xFF);
            buf[4] = (byte)((sampleRate >> 24) & 0xFF);
            buf[5] = channels;
            buf[6] = bitsPerSample;
            Buffer.BlockCopy(pcmBytes, 0, buf, 7, pcmBytes.Length);
            return buf;
        }

        public static ushort ToNormUInt16(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 1.0) return 65535;
            return (ushort)Math.Round(v * 65535.0);
        }

        public static byte[] BuildMouseMovePacket(double nx, double ny)
        {
            ushort ux = ToNormUInt16(nx);
            ushort uy = ToNormUInt16(ny);
            return new byte[]
            {
                PacketTypeMouseMove,
                (byte)(ux & 0xFF),
                (byte)((ux >> 8) & 0xFF),
                (byte)(uy & 0xFF),
                (byte)((uy >> 8) & 0xFF)
            };
        }

        public static byte[] BuildMouseEventPacket(byte actionCode, byte buttonCode, double nx, double ny, int delta)
        {
            ushort ux = ToNormUInt16(nx);
            ushort uy = ToNormUInt16(ny);
            short sd = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, delta));
            return new byte[]
            {
                PacketTypeMouseEvent,
                actionCode,
                buttonCode,
                (byte)(ux & 0xFF),
                (byte)((ux >> 8) & 0xFF),
                (byte)(uy & 0xFF),
                (byte)((uy >> 8) & 0xFF),
                (byte)(sd & 0xFF),
                (byte)((sd >> 8) & 0xFF)
            };
        }

        public static byte[] BuildKeyEventPacket(int vkCode, bool isDown)
        {
            ushort vk = (ushort)(vkCode & 0xFFFF);
            return new byte[]
            {
                PacketTypeKeyEvent,
                isDown ? (byte)1 : (byte)0,
                (byte)(vk & 0xFF),
                (byte)((vk >> 8) & 0xFF)
            };
        }

        public static void WriteFrame(Stream stream, WsOpcode opcode, byte[] payload, bool maskPayload)
        {
            if (payload == null) payload = new byte[0];
            WriteFrame(stream, opcode, payload, 0, payload.Length, maskPayload);
        }

        public static void WriteFrame(Stream stream, WsOpcode opcode, byte[] payload, int offset, int payloadLen, bool maskPayload)
        {
            byte b0 = (byte)(0x80 | ((byte)opcode & 0x0F));
            int headerLen = 2;
            if (payloadLen >= 126 && payloadLen <= 65535) headerLen += 2;
            else if (payloadLen > 65535) headerLen += 8;
            if (maskPayload) headerLen += 4;

            // Coalesce header + payload into a single TCP write for unmasked frames up to 256 KB
            // Prevents TCP_NODELAY from emitting a separate tiny 4-byte header packet before the JPEG payload
            if (!maskPayload && payloadLen > 262144)
            {
                byte[] hdr = new byte[headerLen];
                hdr[0] = b0;
                if (payloadLen <= 65535)
                {
                    hdr[1] = 126;
                    hdr[2] = (byte)((payloadLen >> 8) & 0xFF);
                    hdr[3] = (byte)(payloadLen & 0xFF);
                }
                else
                {
                    hdr[1] = 127;
                    long len64 = payloadLen;
                    for (int i = 7; i >= 0; i--)
                    {
                        hdr[2 + (7 - i)] = (byte)((len64 >> (i * 8)) & 0xFF);
                    }
                }
                stream.Write(hdr, 0, hdr.Length);
                stream.Write(payload, offset, payloadLen);
                return;
            }

            byte[] frame = new byte[headerLen + payloadLen];
            frame[0] = b0;
            int pos = 2;
            byte maskBit = maskPayload ? (byte)0x80 : (byte)0x00;

            if (payloadLen < 126)
            {
                frame[1] = (byte)(maskBit | payloadLen);
            }
            else if (payloadLen <= 65535)
            {
                frame[1] = (byte)(maskBit | 126);
                frame[2] = (byte)((payloadLen >> 8) & 0xFF);
                frame[3] = (byte)(payloadLen & 0xFF);
                pos = 4;
            }
            else
            {
                frame[1] = (byte)(maskBit | 127);
                long len64 = payloadLen;
                for (int i = 7; i >= 0; i--)
                {
                    frame[2 + (7 - i)] = (byte)((len64 >> (i * 8)) & 0xFF);
                }
                pos = 10;
            }

            if (maskPayload)
            {
                FillMaskKeyFast(frame, pos);
                byte m0 = frame[pos];
                byte m1 = frame[pos + 1];
                byte m2 = frame[pos + 2];
                byte m3 = frame[pos + 3];
                pos += 4;
                for (int i = 0; i < payloadLen; i++)
                {
                    byte mk = (i & 3) == 0 ? m0 : ((i & 3) == 1 ? m1 : ((i & 3) == 2 ? m2 : m3));
                    frame[pos + i] = (byte)(payload[offset + i] ^ mk);
                }
            }
            else if (payloadLen > 0)
            {
                Buffer.BlockCopy(payload, offset, frame, pos, payloadLen);
            }

            stream.Write(frame, 0, frame.Length);
        }

        public static WsFrame ReadMessage(Stream stream)
        {
            MemoryStream fragmented = null;
            WsOpcode initialOpcode = WsOpcode.Text;

            while (true)
            {
                byte[] hdr = ReadExact(stream, 2);
                if (hdr == null) return null;

                bool fin = (hdr[0] & 0x80) != 0;
                WsOpcode opcode = (WsOpcode)(hdr[0] & 0x0F);
                bool masked = (hdr[1] & 0x80) != 0;
                long payloadLen = hdr[1] & 0x7F;

                if (payloadLen == 126)
                {
                    byte[] ext = ReadExact(stream, 2);
                    if (ext == null) return null;
                    payloadLen = (ext[0] << 8) | ext[1];
                }
                else if (payloadLen == 127)
                {
                    byte[] ext = ReadExact(stream, 8);
                    if (ext == null) return null;
                    payloadLen = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        payloadLen = (payloadLen << 8) | ext[i];
                    }
                }

                // Guard against oversized malformed packets (max 16 MB per WS message)
                if (payloadLen < 0 || payloadLen > 16 * 1024 * 1024)
                {
                    return null;
                }

                byte[] maskKey = null;
                if (masked)
                {
                    maskKey = ReadExact(stream, 4);
                    if (maskKey == null) return null;
                }

                byte[] payload = payloadLen > 0 ? ReadExact(stream, (int)payloadLen) : new byte[0];
                if (payload == null) return null;

                if (masked && maskKey != null)
                {
                    byte m0 = maskKey[0], m1 = maskKey[1], m2 = maskKey[2], m3 = maskKey[3];
                    for (int i = 0; i < payload.Length; i++)
                    {
                        byte mk = (i & 3) == 0 ? m0 : ((i & 3) == 1 ? m1 : ((i & 3) == 2 ? m2 : m3));
                        payload[i] = (byte)(payload[i] ^ mk);
                    }
                }

                if (opcode == WsOpcode.Close || opcode == WsOpcode.Ping || opcode == WsOpcode.Pong)
                {
                    return new WsFrame { Opcode = opcode, Payload = payload };
                }

                if (fragmented == null)
                {
                    if (fin)
                    {
                        return new WsFrame { Opcode = opcode, Payload = payload };
                    }
                    initialOpcode = opcode;
                    fragmented = new MemoryStream();
                    fragmented.Write(payload, 0, payload.Length);
                }
                else
                {
                    fragmented.Write(payload, 0, payload.Length);
                    if (fin)
                    {
                        byte[] full = fragmented.ToArray();
                        fragmented.Dispose();
                        return new WsFrame { Opcode = initialOpcode, Payload = full };
                    }
                }
            }
        }

        public static byte[] ReadExact(Stream stream, int count)
        {
            byte[] buf = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buf, offset, count - offset);
                if (read <= 0)
                {
                    return null;
                }
                offset += read;
            }
            return buf;
        }
    }
}
