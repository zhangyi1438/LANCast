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

    // Zero-dependency RFC 6455 WebSocket framer & binary video/audio packet helpers
    public static class WebSocketProtocol
    {
        private const string WsMagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

        public const byte PacketTypeVideo = 0x01;
        public const byte PacketTypeAudio = 0x02;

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

        public static void WriteFrame(Stream stream, WsOpcode opcode, byte[] payload, bool maskPayload)
        {
            if (payload == null) payload = new byte[0];
            int payloadLen = payload.Length;

            byte b0 = (byte)(0x80 | ((byte)opcode & 0x0F));
            int headerLen = 2;
            if (payloadLen >= 126 && payloadLen <= 65535) headerLen += 2;
            else if (payloadLen > 65535) headerLen += 8;
            if (maskPayload) headerLen += 4;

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
                byte[] maskKey = new byte[4];
                using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
                {
                    rng.GetBytes(maskKey);
                }
                frame[pos++] = maskKey[0];
                frame[pos++] = maskKey[1];
                frame[pos++] = maskKey[2];
                frame[pos++] = maskKey[3];
                for (int i = 0; i < payloadLen; i++)
                {
                    frame[pos + i] = (byte)(payload[i] ^ maskKey[i & 3]);
                }
            }
            else
            {
                Buffer.BlockCopy(payload, 0, frame, pos, payloadLen);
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
                    for (int i = 0; i < payload.Length; i++)
                    {
                        payload[i] = (byte)(payload[i] ^ maskKey[i & 3]);
                    }
                }

                // Control frames (Close/Ping/Pong) are never fragmented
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
