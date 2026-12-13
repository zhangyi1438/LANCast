package com.lancast.app;

import android.content.Context;
import android.net.wifi.WifiManager;
import org.json.JSONObject;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.Enumeration;
import java.util.HashMap;
import java.util.Iterator;
import java.util.List;
import java.util.Map;
import java.util.UUID;

public class LanDiscovery {
    public interface Listener {
        void onDevicesUpdated(List<Protocol.DiscoveredDevice> devices);
    }

    private final Context appContext;
    private final Listener listener;
    private final String clientId = UUID.randomUUID().toString().substring(0, 10);
    private final Map<String, Protocol.DiscoveredDevice> devices = new HashMap<>();

    private WifiManager.MulticastLock multicastLock;
    private DatagramSocket socket;
    private Thread listenThread;
    private Thread cleanupThread;
    private volatile boolean running;

    public LanDiscovery(Context context, Listener listener) {
        this.appContext = context.getApplicationContext();
        this.listener = listener;
    }

    public void start() {
        if (running) return;
        running = true;

        try {
            WifiManager wm = (WifiManager) appContext.getSystemService(Context.WIFI_SERVICE);
            if (wm != null) {
                multicastLock = wm.createMulticastLock("LanCastDiscovery");
                multicastLock.setReferenceCounted(true);
                multicastLock.acquire();
            }
        } catch (Exception ignored) {
        }

        listenThread = new Thread(this::listenLoop, "LanCast-UdpListen");
        listenThread.setDaemon(true);
        listenThread.start();

        cleanupThread = new Thread(this::cleanupLoop, "LanCast-UdpCleanup");
        cleanupThread.setDaemon(true);
        cleanupThread.start();

        sendProbeAsync();
    }

    public void stop() {
        running = false;
        if (socket != null) {
            try { socket.close(); } catch (Exception ignored) {}
            socket = null;
        }
        if (multicastLock != null && multicastLock.isHeld()) {
            try { multicastLock.release(); } catch (Exception ignored) {}
        }
        multicastLock = null;
    }

    public void sendProbeAsync() {
        Thread t = new Thread(this::sendProbeInternal, "LanCast-UdpProbe");
        t.setDaemon(true);
        t.start();
    }

    private void sendProbeInternal() {
        try {
            JSONObject obj = new JSONObject();
            obj.put("magic", Protocol.DISCOVERY_MAGIC);
            obj.put("type", "probe");
            obj.put("from", clientId);
            byte[] data = obj.toString().getBytes(StandardCharsets.UTF_8);

            List<InetAddress> targets = new ArrayList<>();
            targets.add(InetAddress.getByName("255.255.255.255"));

            try {
                Enumeration<NetworkInterface> nics = NetworkInterface.getNetworkInterfaces();
                while (nics != null && nics.hasMoreElements()) {
                    NetworkInterface nic = nics.nextElement();
                    if (!nic.isUp() || nic.isLoopback()) continue;
                    for (InterfaceAddress ia : nic.getInterfaceAddresses()) {
                        InetAddress bcast = ia.getBroadcast();
                        if (bcast != null && !targets.contains(bcast)) {
                            targets.add(bcast);
                        }
                    }
                }
            } catch (Exception ignored) {
            }

            try (DatagramSocket sender = new DatagramSocket()) {
                sender.setBroadcast(true);
                for (InetAddress addr : targets) {
                    try {
                        DatagramPacket pkt = new DatagramPacket(data, data.length, addr, Protocol.DISCOVERY_PORT);
                        sender.send(pkt);
                    } catch (Exception ignored) {
                    }
                }
            }
        } catch (Exception ignored) {
        }
    }

    private void listenLoop() {
        try {
            socket = new DatagramSocket(null);
            socket.setReuseAddress(true);
            socket.setBroadcast(true);
            socket.bind(new InetSocketAddress(Protocol.DISCOVERY_PORT));

            byte[] buf = new byte[4096];
            while (running && socket != null && !socket.isClosed()) {
                DatagramPacket pkt = new DatagramPacket(buf, buf.length);
                socket.receive(pkt);
                String raw = new String(pkt.getData(), pkt.getOffset(), pkt.getLength(), StandardCharsets.UTF_8);
                JSONObject json = new JSONObject(raw);
                if (!Protocol.DISCOVERY_MAGIC.equals(json.optString("magic"))) continue;
                if (!"beacon".equals(json.optString("type"))) continue;

                String devId = json.optString("deviceId", "");
                if (devId.isEmpty()) continue;

                Protocol.DiscoveredDevice d = new Protocol.DiscoveredDevice();
                d.deviceId = devId;
                d.machineName = json.optString("machineName", pkt.getAddress().getHostAddress());
                d.ip = pkt.getAddress().getHostAddress();
                d.port = json.optInt("port", 19527);
                d.screenWidth = json.optInt("screenWidth", 1920);
                d.screenHeight = json.optInt("screenHeight", 1080);
                d.monitorCount = json.optInt("monitorCount", 1);
                d.requirePassword = json.optBoolean("requirePassword", true);
                d.audioEnabled = json.optBoolean("audioEnabled", true);
                d.lastSeenMs = System.currentTimeMillis();

                String key = d.deviceId + "@" + d.ip + ":" + d.port;
                synchronized (devices) {
                    devices.put(key, d);
                }
                notifyUpdated();
            }
        } catch (Exception ignored) {
        }
    }

    private void cleanupLoop() {
        while (running) {
            try {
                Thread.sleep(2500);
            } catch (InterruptedException e) {
                break;
            }
            if (!running) break;
            long cutoff = System.currentTimeMillis() - 9000;
            boolean changed = false;
            synchronized (devices) {
                Iterator<Map.Entry<String, Protocol.DiscoveredDevice>> it = devices.entrySet().iterator();
                while (it.hasNext()) {
                    if (it.next().getValue().lastSeenMs < cutoff) {
                        it.remove();
                        changed = true;
                    }
                }
            }
            if (changed) notifyUpdated();
        }
    }

    private void notifyUpdated() {
        if (listener == null) return;
        List<Protocol.DiscoveredDevice> snapshot;
        synchronized (devices) {
            snapshot = new ArrayList<>(devices.values());
        }
        Collections.sort(snapshot, Comparator.comparing(a -> a.machineName == null ? "" : a.machineName.toLowerCase()));
        listener.onDevicesUpdated(snapshot);
    }
}
