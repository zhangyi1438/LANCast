package com.lancast.app;

import android.util.Base64;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.List;
import java.util.Random;

public final class Protocol {
    public static final int DISCOVERY_PORT = 19528;
    public static final String DISCOVERY_MAGIC = "LANCAST_DISCOVERY_V1";
    private static final String WS_MAGIC_GUID = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    public static final int OPCODE_CONT = 0x0;
    public static final int OPCODE_TEXT = 0x1;
    public static final int OPCODE_BINARY = 0x2;
    public static final int OPCODE_CLOSE = 0x8;
    public static final int OPCODE_PING = 0x9;
    public static final int OPCODE_PONG = 0xA;

    public static final byte PKT_VIDEO = 0x01;
    public static final byte PKT_AUDIO = 0x02;
    public static final byte PKT_MOUSE_MOVE = 0x03;
    public static final byte PKT_MOUSE_EVENT = 0x04;
    public static final byte PKT_KEY_EVENT = 0x05;
    public static final byte PKT_VIDEO_DELTA = 0x06;

    public static final byte MOUSE_DOWN = 1;
    public static final byte MOUSE_UP = 2;
    public static final byte MOUSE_WHEEL = 3;
    public static final byte MOUSE_HWHEEL = 4;

    public static final byte BTN_LEFT = 0;
    public static final byte BTN_RIGHT = 1;
    public static final byte BTN_MIDDLE = 2;

    private static final Object MASK_LOCK = new Object();
    private static final Random MASK_RNG = new Random(new SecureRandom().nextLong());

    public static class VideoTile {
        public int x;
        public int y;
        public int width;
        public int height;
        public byte[] jpegBytes;
    }

    public static class WsFrame {
        public int opcode;
        public byte[] payload;
    }

    public static class MonitorInfo {
        public int index;
        public String name;
        public int width;
        public int height;
        public boolean isPrimary;
    }

    public static class DiscoveredDevice {
        public String deviceId;
        public String machineName;
        public String ip;
        public int port;
        public int screenWidth;
        public int screenHeight;
        public int monitorCount;
        public boolean requirePassword;
        public boolean audioEnabled;
        public long lastSeenMs;
    }

    public static class SharedFileItem {
        public String name;
        public long size;
        public String modified;
    }

    public static class AuthInfo {
        public String token;
        public String machineName;
        public boolean canControl;
        public boolean audioEnabled;
        public boolean fileTransferEnabled;
        public boolean clipboardEnabled;
        public List<MonitorInfo> monitors = new ArrayList<>();
        public int monitorIndex;
        public int quality = 72;
        public int fps = 30;
        public int scalePercent = 75;
    }

    public static String computeAcceptKey(String wsKey) {
        try {
            MessageDigest md = MessageDigest.getInstance("SHA-1");
            byte[] hash = md.digest((wsKey.trim() + WS_MAGIC_GUID).getBytes(StandardCharsets.US_ASCII));
            return Base64.encodeToString(hash, Base64.NO_WRAP);
        } catch (Exception e) {
            throw new RuntimeException(e);
        }
    }

    public static int toNormUInt16(float v) {
        if (v <= 0f) return 0;
        if (v >= 1f) return 65535;
        return Math.round(v * 65535f);
    }

    public static byte[] buildMouseEventPacket(byte action, byte btn, float nx, float ny, int delta) {
        int ux = toNormUInt16(nx);
        int uy = toNormUInt16(ny);
        int sd = Math.max(-32768, Math.min(32767, delta));
        return new byte[] {
            PKT_MOUSE_EVENT,
            action,
            btn,
            (byte) (ux & 0xFF),
            (byte) ((ux >> 8) & 0xFF),
            (byte) (uy & 0xFF),
            (byte) ((uy >> 8) & 0xFF),
            (byte) (sd & 0xFF),
            (byte) ((sd >> 8) & 0xFF)
        };
    }

    public static byte[] buildKeyEventPacket(int vk, boolean isDown) {
        return new byte[] {
            PKT_KEY_EVENT,
            (byte) (isDown ? 1 : 0),
            (byte) (vk & 0xFF),
            (byte) ((vk >> 8) & 0xFF)
        };
    }

    public static void writeFrame(OutputStream out, int opcode, byte[] payload, boolean mask) throws IOException {
        if (payload == null) payload = new byte[0];
        int len = payload.length;
        int headerLen = 2 + (len >= 126 && len <= 65535 ? 2 : (len > 65535 ? 8 : 0)) + (mask ? 4 : 0);
        byte[] frame = new byte[headerLen + len];
        frame[0] = (byte) (0x80 | (opcode & 0x0F));
        int maskBit = mask ? 0x80 : 0;
        int pos = 2;

        if (len < 126) {
            frame[1] = (byte) (maskBit | len);
        } else if (len <= 65535) {
            frame[1] = (byte) (maskBit | 126);
            frame[2] = (byte) ((len >> 8) & 0xFF);
            frame[3] = (byte) (len & 0xFF);
            pos = 4;
        } else {
            frame[1] = (byte) (maskBit | 127);
            long l64 = len;
            for (int i = 7; i >= 0; i--) {
                frame[2 + (7 - i)] = (byte) ((l64 >> (i * 8)) & 0xFF);
            }
            pos = 10;
        }

        if (mask) {
            int r;
            synchronized (MASK_LOCK) {
                r = MASK_RNG.nextInt();
            }
            byte m0 = (byte) (r & 0xFF);
            byte m1 = (byte) ((r >> 8) & 0xFF);
            byte m2 = (byte) ((r >> 16) & 0xFF);
            byte m3 = (byte) (((r >> 24) & 0xFF) ^ 0xA5);
            frame[pos++] = m0;
            frame[pos++] = m1;
            frame[pos++] = m2;
            frame[pos++] = m3;
            for (int i = 0; i < len; i++) {
                byte mk = (i & 3) == 0 ? m0 : ((i & 3) == 1 ? m1 : ((i & 3) == 2 ? m2 : m3));
                frame[pos + i] = (byte) (payload[i] ^ mk);
            }
        } else if (len > 0) {
            System.arraycopy(payload, 0, frame, pos, len);
        }

        out.write(frame);
        out.flush();
    }

    public static WsFrame readMessage(InputStream in) throws IOException {
        ByteArrayOutputStream frag = null;
        int initOpcode = OPCODE_TEXT;

        while (true) {
            byte[] hdr = readExact(in, 2);
            if (hdr == null) return null;

            boolean fin = (hdr[0] & 0x80) != 0;
            int opcode = hdr[0] & 0x0F;
            boolean masked = (hdr[1] & 0x80) != 0;
            long len = hdr[1] & 0x7F;

            if (len == 126) {
                byte[] ext = readExact(in, 2);
                if (ext == null) return null;
                len = ((ext[0] & 0xFF) << 8) | (ext[1] & 0xFF);
            } else if (len == 127) {
                byte[] ext = readExact(in, 8);
                if (ext == null) return null;
                len = 0;
                for (int i = 0; i < 8; i++) {
                    len = (len << 8) | (ext[i] & 0xFF);
                }
            }

            if (len < 0 || len > 16 * 1024 * 1024) return null;

            byte[] maskKey = masked ? readExact(in, 4) : null;
            if (masked && maskKey == null) return null;

            byte[] payload = len > 0 ? readExact(in, (int) len) : new byte[0];
            if (payload == null) return null;

            if (masked) {
                for (int i = 0; i < payload.length; i++) {
                    payload[i] = (byte) (payload[i] ^ maskKey[i & 3]);
                }
            }

            if (opcode == OPCODE_CLOSE || opcode == OPCODE_PING || opcode == OPCODE_PONG) {
                WsFrame f = new WsFrame();
                f.opcode = opcode;
                f.payload = payload;
                return f;
            }

            if (frag == null) {
                if (fin) {
                    WsFrame f = new WsFrame();
                    f.opcode = opcode;
                    f.payload = payload;
                    return f;
                }
                initOpcode = opcode;
                frag = new ByteArrayOutputStream();
                frag.write(payload);
            } else {
                frag.write(payload);
                if (fin) {
                    WsFrame f = new WsFrame();
                    f.opcode = initOpcode;
                    f.payload = frag.toByteArray();
                    return f;
                }
            }
        }
    }

    private static byte[] readExact(InputStream in, int count) throws IOException {
        byte[] buf = new byte[count];
        int off = 0;
        while (off < count) {
            int n = in.read(buf, off, count - off);
            if (n <= 0) return null;
            off += n;
        }
        return buf;
    }
}
