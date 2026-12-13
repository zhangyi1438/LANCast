package com.lancast.app;

import android.os.Build;
import android.util.Base64;
import org.json.JSONArray;
import org.json.JSONObject;
import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URL;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.atomic.AtomicInteger;

public class LanCastClient {
    public interface Listener {
        void onAuthenticated(Protocol.AuthInfo info);
        void onAuthFailed(String error);
        void onVideoFrame(byte[] jpegBytes, int width, int height, int monitorIndex);
        void onVideoDelta(int width, int height, List<Protocol.VideoTile> tiles, int totalBytes);
        void onAudioPacket(byte[] pcmBytes, int sampleRate, int channels);
        void onClipboardReceived(String text);
        void onMonitorsUpdated(List<Protocol.MonitorInfo> monitors);
        void onPermissionChanged(boolean canControl);
        void onLatencyUpdated(int rttMs);
        void onDisconnected(String reason);
    }

    public interface ProgressCallback {
        void onProgress(long done, long total);
    }

    private final Listener listener;
    private final Object sendLock = new Object();
    private final Object mouseWaitLock = new Object();
    private final AtomicInteger pendingMousePacked = new AtomicInteger(-1);
    private final ExecutorService sendExecutor = Executors.newSingleThreadExecutor(r -> {
        Thread t = new Thread(r, "LanCast-CtrlSend");
        t.setDaemon(true);
        return t;
    });

    private Socket socket;
    private InputStream in;
    private OutputStream out;
    private String host;
    private int port;
    private volatile String token = "";
    private volatile boolean connected;

    public LanCastClient(Listener listener) {
        this.listener = listener;
    }

    public boolean isConnected() { return connected; }
    public String getHost() { return host; }
    public int getPort() { return port; }
    public String getToken() { return token; }

    public void connectAsync(String host, int port, String password) {
        Thread t = new Thread(() -> {
            try {
                connectBlocking(host, port, password);
            } catch (Exception e) {
                if (listener != null) {
                    listener.onAuthFailed("连接失败: " + (e.getMessage() != null ? e.getMessage() : e.getClass().getSimpleName()));
                }
            }
        }, "LanCast-Connect");
        t.setDaemon(true);
        t.start();
    }

    private void connectBlocking(String host, int port, String password) throws IOException {
        disconnect();
        this.host = host;
        this.port = port;

        socket = new Socket();
        socket.setTcpNoDelay(true);
        socket.setReceiveBufferSize(524288);
        socket.setSendBufferSize(65536);
        socket.connect(new InetSocketAddress(host, port), 5000);
        socket.setSoTimeout(10000);

        in = new BufferedInputStream(socket.getInputStream(), 65536);
        out = socket.getOutputStream();

        byte[] keyBytes = new byte[16];
        new SecureRandom().nextBytes(keyBytes);
        String wsKey = Base64.encodeToString(keyBytes, Base64.NO_WRAP);
        String expectedAccept = Protocol.computeAcceptKey(wsKey);

        String req =
            "GET /ws HTTP/1.1\r\n" +
            "Host: " + host + ":" + port + "\r\n" +
            "Upgrade: websocket\r\n" +
            "Connection: Upgrade\r\n" +
            "Sec-WebSocket-Key: " + wsKey + "\r\n" +
            "Sec-WebSocket-Version: 13\r\n\r\n";
        out.write(req.getBytes(StandardCharsets.US_ASCII));
        out.flush();

        ByteArrayOutputStream hdrOut = new ByteArrayOutputStream();
        int match = 0;
        while (hdrOut.size() < 8192) {
            int b = in.read();
            if (b < 0) throw new IOException("握手连接意外中断");
            hdrOut.write(b);
            if ((match == 0 && b == '\r') || (match == 1 && b == '\n') ||
                (match == 2 && b == '\r') || (match == 3 && b == '\n')) {
                match++;
                if (match == 4) break;
            } else {
                match = (b == '\r') ? 1 : 0;
            }
        }

        String respHdr = new String(hdrOut.toByteArray(), StandardCharsets.US_ASCII);
        if (!respHdr.startsWith("HTTP/1.1 101") || !respHdr.contains(expectedAccept)) {
            throw new IOException("WebSocket 握手失败");
        }

        socket.setSoTimeout(0);
        connected = true;

        Thread readThread = new Thread(this::readLoop, "LanCast-Read");
        readThread.setDaemon(true);
        readThread.start();

        Thread pingThread = new Thread(this::pingLoop, "LanCast-Ping");
        pingThread.setDaemon(true);
        pingThread.start();

        Thread mouseThread = new Thread(this::mouseSendLoop, "LanCast-MouseSend");
        mouseThread.setPriority(Thread.NORM_PRIORITY + 1);
        mouseThread.setDaemon(true);
        mouseThread.start();

        try {
            JSONObject auth = new JSONObject();
            auth.put("type", "auth");
            auth.put("password", password == null ? "" : password);
            String model = Build.MODEL != null ? Build.MODEL : "Android";
            auth.put("clientName", model + " (APK)");
            auth.put("clientType", "mobile");
            auth.put("supportsDelta", true);
            sendJson(auth);
        } catch (Exception ignored) {
        }
    }

    public void disconnect() {
        boolean was = connected;
        connected = false;
        synchronized (mouseWaitLock) {
            mouseWaitLock.notifyAll();
        }
        if (was && out != null) {
            synchronized (sendLock) {
                try { Protocol.writeFrame(out, Protocol.OPCODE_CLOSE, new byte[0], true); } catch (Exception ignored) {}
            }
        }
        if (socket != null) {
            try { socket.close(); } catch (Exception ignored) {}
            socket = null;
        }
    }

    // Lock-free coalesced 5-byte binary mouse move (UI thread never blocks)
    public void sendMouseMoveFast(float nx, float ny) {
        if (!connected) return;
        int ux = Protocol.toNormUInt16(nx);
        int uy = Protocol.toNormUInt16(ny);
        pendingMousePacked.set((ux << 16) | uy);
        synchronized (mouseWaitLock) {
            mouseWaitLock.notify();
        }
    }

    public void sendMouseEvent(byte action, byte btn, float nx, float ny, int delta) {
        if (!connected) return;
        pendingMousePacked.set(-1);
        byte[] pkt = Protocol.buildMouseEventPacket(action, btn, nx, ny, delta);
        sendBinaryAsync(pkt);
    }

    public void sendKey(int vk, boolean isDown) {
        if (!connected) return;
        sendBinaryAsync(Protocol.buildKeyEventPacket(vk, isDown));
    }

    public void sendText(String text) {
        if (!connected || text == null || text.isEmpty()) return;
        try {
            JSONObject obj = new JSONObject();
            obj.put("type", "text");
            obj.put("text", text);
            sendJsonAsync(obj);
        } catch (Exception ignored) {}
    }

    public void sendShortcut(String name) {
        if (!connected || name == null || name.isEmpty()) return;
        try {
            JSONObject obj = new JSONObject();
            obj.put("type", "shortcut");
            obj.put("name", name);
            sendJsonAsync(obj);
        } catch (Exception ignored) {}
    }

    public void sendSettings(int monitorIndex, int quality, int fps, int scalePercent, boolean audio) {
        if (!connected) return;
        try {
            JSONObject obj = new JSONObject();
            obj.put("type", "settings");
            obj.put("monitorIndex", monitorIndex);
            obj.put("quality", quality);
            obj.put("fps", fps);
            obj.put("scale", scalePercent);
            obj.put("audio", audio);
            sendJsonAsync(obj);
        } catch (Exception ignored) {}
    }

    public void requestClipboard() {
        if (!connected) return;
        try {
            JSONObject obj = new JSONObject();
            obj.put("type", "clipboard_get");
            sendJsonAsync(obj);
        } catch (Exception ignored) {}
    }

    public void sendClipboard(String text) {
        if (!connected) return;
        try {
            JSONObject obj = new JSONObject();
            obj.put("type", "clipboard_set");
            obj.put("text", text == null ? "" : text);
            sendJsonAsync(obj);
        } catch (Exception ignored) {}
    }

    // HTTP File Transfer API
    public List<Protocol.SharedFileItem> listRemoteFiles() throws Exception {
        String urlStr = "http://" + host + ":" + port + "/api/files?token=" + URLEncoder.encode(token, "UTF-8");
        HttpURLConnection conn = (HttpURLConnection) new URL(urlStr).openConnection();
        conn.setConnectTimeout(6000);
        conn.setReadTimeout(10000);
        try {
            if (conn.getResponseCode() != 200) throw new IOException("HTTP " + conn.getResponseCode());
            String body = readStreamString(conn.getInputStream());
            JSONObject root = new JSONObject(body);
            JSONArray arr = root.optJSONArray("files");
            List<Protocol.SharedFileItem> list = new ArrayList<>();
            if (arr != null) {
                for (int i = 0; i < arr.length(); i++) {
                    JSONObject o = arr.getJSONObject(i);
                    Protocol.SharedFileItem item = new Protocol.SharedFileItem();
                    item.name = o.optString("name", "");
                    item.size = o.optLong("size", 0);
                    item.modified = o.optString("modified", "");
                    list.add(item);
                }
            }
            return list;
        } finally {
            conn.disconnect();
        }
    }

    public void uploadFile(String fileName, InputStream fileIn, long fileSize, ProgressCallback cb) throws Exception {
        String urlStr = "http://" + host + ":" + port + "/api/files/upload?name="
            + URLEncoder.encode(fileName, "UTF-8") + "&token=" + URLEncoder.encode(token, "UTF-8");
        HttpURLConnection conn = (HttpURLConnection) new URL(urlStr).openConnection();
        conn.setRequestMethod("POST");
        conn.setDoOutput(true);
        conn.setConnectTimeout(10000);
        conn.setReadTimeout(120000);
        conn.setRequestProperty("Content-Type", "application/octet-stream");
        if (fileSize >= 0) {
            conn.setFixedLengthStreamingMode(fileSize);
        } else {
            conn.setChunkedStreamingMode(65536);
        }

        try {
            byte[] buf = new byte[65536];
            long sent = 0;
            try (OutputStream reqOut = conn.getOutputStream()) {
                int n;
                while ((n = fileIn.read(buf)) > 0) {
                    reqOut.write(buf, 0, n);
                    sent += n;
                    if (cb != null) cb.onProgress(sent, fileSize);
                }
                reqOut.flush();
            }
            if (conn.getResponseCode() != 200) {
                throw new IOException("上传失败 HTTP " + conn.getResponseCode());
            }
        } finally {
            conn.disconnect();
        }
    }

    public void downloadFile(String remoteName, OutputStream fileOut, ProgressCallback cb) throws Exception {
        String urlStr = "http://" + host + ":" + port + "/api/files/download?name="
            + URLEncoder.encode(remoteName, "UTF-8") + "&token=" + URLEncoder.encode(token, "UTF-8");
        HttpURLConnection conn = (HttpURLConnection) new URL(urlStr).openConnection();
        conn.setConnectTimeout(10000);
        conn.setReadTimeout(120000);
        try {
            if (conn.getResponseCode() != 200) throw new IOException("下载失败 HTTP " + conn.getResponseCode());
            long total = conn.getContentLengthLong();
            long recv = 0;
            byte[] buf = new byte[65536];
            try (InputStream respIn = conn.getInputStream()) {
                int n;
                while ((n = respIn.read(buf)) > 0) {
                    fileOut.write(buf, 0, n);
                    recv += n;
                    if (cb != null) cb.onProgress(recv, total);
                }
            }
        } finally {
            conn.disconnect();
        }
    }

    public void deleteRemoteFile(String remoteName) throws Exception {
        String urlStr = "http://" + host + ":" + port + "/api/files?name="
            + URLEncoder.encode(remoteName, "UTF-8") + "&token=" + URLEncoder.encode(token, "UTF-8");
        HttpURLConnection conn = (HttpURLConnection) new URL(urlStr).openConnection();
        conn.setRequestMethod("DELETE");
        conn.setConnectTimeout(6000);
        conn.setReadTimeout(10000);
        try {
            conn.getResponseCode();
        } finally {
            conn.disconnect();
        }
    }

    private void mouseSendLoop() {
        byte[] buf = new byte[5];
        buf[0] = Protocol.PKT_MOUSE_MOVE;
        while (connected) {
            int packed = pendingMousePacked.getAndSet(-1);
            if (packed < 0) {
                synchronized (mouseWaitLock) {
                    if (pendingMousePacked.get() < 0 && connected) {
                        try { mouseWaitLock.wait(100); } catch (InterruptedException ignored) { break; }
                    }
                }
                continue;
            }
            int ux = (packed >>> 16) & 0xFFFF;
            int uy = packed & 0xFFFF;
            buf[1] = (byte) (ux & 0xFF);
            buf[2] = (byte) ((ux >> 8) & 0xFF);
            buf[3] = (byte) (uy & 0xFF);
            buf[4] = (byte) ((uy >> 8) & 0xFF);
            sendBinary(buf);
        }
    }

    private void sendBinaryAsync(byte[] payload) {
        sendExecutor.execute(() -> sendBinary(payload));
    }

    private void sendJsonAsync(JSONObject obj) {
        sendExecutor.execute(() -> sendJson(obj));
    }

    private void sendBinary(byte[] payload) {
        if (!connected || out == null) return;
        synchronized (sendLock) {
            if (!connected || out == null) return;
            try {
                Protocol.writeFrame(out, Protocol.OPCODE_BINARY, payload, true);
            } catch (Exception e) {
                handleDisconnect("发送控制数据失败");
            }
        }
    }

    private void sendJson(JSONObject obj) {
        if (!connected || out == null) return;
        byte[] bytes = obj.toString().getBytes(StandardCharsets.UTF_8);
        synchronized (sendLock) {
            if (!connected || out == null) return;
            try {
                Protocol.writeFrame(out, Protocol.OPCODE_TEXT, bytes, true);
            } catch (Exception e) {
                handleDisconnect("发送指令失败");
            }
        }
    }

    private void readLoop() {
        String reason = "连接已断开";
        try {
            while (connected && in != null) {
                Protocol.WsFrame frame = Protocol.readMessage(in);
                if (frame == null) break;
                if (frame.opcode == Protocol.OPCODE_CLOSE) {
                    reason = "远程主机关闭了连接";
                    break;
                }
                if (frame.opcode == Protocol.OPCODE_PING) {
                    synchronized (sendLock) {
                        if (connected && out != null) {
                            Protocol.writeFrame(out, Protocol.OPCODE_PONG, frame.payload, true);
                        }
                    }
                    continue;
                }
                if (frame.opcode == Protocol.OPCODE_BINARY) {
                    handleBinary(frame.payload);
                } else if (frame.opcode == Protocol.OPCODE_TEXT) {
                    handleText(new String(frame.payload, StandardCharsets.UTF_8));
                }
            }
        } catch (Exception e) {
            if (connected) reason = "网络中断: " + e.getMessage();
        } finally {
            handleDisconnect(reason);
        }
    }

    private void handleBinary(byte[] data) {
        if (data == null || data.length < 2 || listener == null) return;
        byte type = data[0];
        if (type == Protocol.PKT_VIDEO && data.length > 14) {
            int monIdx = data[1] & 0xFF;
            int w = (data[2] & 0xFF) | ((data[3] & 0xFF) << 8);
            int h = (data[4] & 0xFF) | ((data[5] & 0xFF) << 8);
            byte[] jpeg = new byte[data.length - 14];
            System.arraycopy(data, 14, jpeg, 0, jpeg.length);
            listener.onVideoFrame(jpeg, w, h, monIdx);
        } else if (type == Protocol.PKT_VIDEO_DELTA && data.length > 8) {
            int w = (data[2] & 0xFF) | ((data[3] & 0xFF) << 8);
            int h = (data[4] & 0xFF) | ((data[5] & 0xFF) << 8);
            int count = (data[6] & 0xFF) | ((data[7] & 0xFF) << 8);
            int pos = 8;
            List<Protocol.VideoTile> tiles = new ArrayList<>(count);
            for (int i = 0; i < count && pos + 12 <= data.length; i++) {
                Protocol.VideoTile tile = new Protocol.VideoTile();
                tile.x = (data[pos] & 0xFF) | ((data[pos + 1] & 0xFF) << 8);
                tile.y = (data[pos + 2] & 0xFF) | ((data[pos + 3] & 0xFF) << 8);
                tile.width = (data[pos + 4] & 0xFF) | ((data[pos + 5] & 0xFF) << 8);
                tile.height = (data[pos + 6] & 0xFF) | ((data[pos + 7] & 0xFF) << 8);
                int jlen = (data[pos + 8] & 0xFF) | ((data[pos + 9] & 0xFF) << 8)
                         | ((data[pos + 10] & 0xFF) << 16) | ((data[pos + 11] & 0xFF) << 24);
                pos += 12;
                if (jlen < 0 || pos + jlen > data.length) break;
                tile.jpegBytes = new byte[jlen];
                System.arraycopy(data, pos, tile.jpegBytes, 0, jlen);
                pos += jlen;
                tiles.add(tile);
            }
            if (!tiles.isEmpty()) {
                listener.onVideoDelta(w, h, tiles, data.length);
            }
        } else if (type == Protocol.PKT_AUDIO && data.length > 7) {
            int rate = (data[1] & 0xFF) | ((data[2] & 0xFF) << 8)
                     | ((data[3] & 0xFF) << 16) | ((data[4] & 0xFF) << 24);
            int ch = data[5] & 0xFF;
            byte[] pcm = new byte[data.length - 7];
            System.arraycopy(data, 7, pcm, 0, pcm.length);
            listener.onAudioPacket(pcm, rate, ch);
        }
    }

    private void handleText(String raw) {
        if (listener == null) return;
        try {
            JSONObject msg = new JSONObject(raw);
            String type = msg.optString("type", "");
            if ("auth_result".equals(type)) {
                if (!msg.optBoolean("ok", false)) {
                    listener.onAuthFailed(msg.optString("error", "认证失败"));
                    disconnect();
                    return;
                }
                token = msg.optString("token", "");
                Protocol.AuthInfo info = new Protocol.AuthInfo();
                info.token = token;
                info.machineName = msg.optString("machineName", host);
                info.canControl = msg.optBoolean("canControl", false);
                info.audioEnabled = msg.optBoolean("audioEnabled", false);
                info.fileTransferEnabled = msg.optBoolean("fileTransferEnabled", false);
                info.clipboardEnabled = msg.optBoolean("clipboardEnabled", false);
                info.monitors = parseMonitors(msg.optJSONArray("monitors"));
                JSONObject st = msg.optJSONObject("settings");
                if (st != null) {
                    info.monitorIndex = st.optInt("monitorIndex", 0);
                    info.quality = st.optInt("quality", 72);
                    info.fps = st.optInt("fps", 30);
                    info.scalePercent = st.optInt("scale", 75);
                }
                listener.onAuthenticated(info);
            } else if ("pong".equals(type)) {
                long t = msg.optLong("t", 0);
                if (t > 0) {
                    listener.onLatencyUpdated((int) Math.max(0, System.currentTimeMillis() - t));
                }
            } else if ("clipboard".equals(type)) {
                listener.onClipboardReceived(msg.optString("text", ""));
            } else if ("monitors".equals(type)) {
                listener.onMonitorsUpdated(parseMonitors(msg.optJSONArray("monitors")));
            } else if ("permission".equals(type)) {
                listener.onPermissionChanged(msg.optBoolean("canControl", false));
            } else if ("kicked".equals(type)) {
                handleDisconnect(msg.optString("reason", "已被主机断开"));
            }
        } catch (Exception ignored) {
        }
    }

    private static List<Protocol.MonitorInfo> parseMonitors(JSONArray arr) {
        List<Protocol.MonitorInfo> list = new ArrayList<>();
        if (arr == null) return list;
        for (int i = 0; i < arr.length(); i++) {
            JSONObject o = arr.optJSONObject(i);
            if (o == null) continue;
            Protocol.MonitorInfo m = new Protocol.MonitorInfo();
            m.index = o.optInt("index", i);
            m.name = o.optString("name", "显示器 " + (i + 1));
            m.width = o.optInt("width", 1920);
            m.height = o.optInt("height", 1080);
            m.isPrimary = o.optBoolean("isPrimary", i == 0);
            list.add(m);
        }
        return list;
    }

    private void pingLoop() {
        while (connected) {
            try {
                Thread.sleep(2000);
            } catch (InterruptedException e) {
                break;
            }
            if (connected && !token.isEmpty()) {
                try {
                    JSONObject p = new JSONObject();
                    p.put("type", "ping");
                    p.put("t", System.currentTimeMillis());
                    sendJson(p);
                } catch (Exception ignored) {}
            }
        }
    }

    private void handleDisconnect(String reason) {
        if (!connected) return;
        connected = false;
        synchronized (mouseWaitLock) {
            mouseWaitLock.notifyAll();
        }
        if (socket != null) {
            try { socket.close(); } catch (Exception ignored) {}
        }
        if (listener != null) {
            listener.onDisconnected(reason);
        }
    }

    private static String readStreamString(InputStream is) throws IOException {
        ByteArrayOutputStream baos = new ByteArrayOutputStream();
        byte[] buf = new byte[8192];
        int n;
        while ((n = is.read(buf)) > 0) baos.write(buf, 0, n);
        return new String(baos.toByteArray(), StandardCharsets.UTF_8);
    }
}
