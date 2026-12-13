using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using LanCast.Models;

namespace LanCast.Core
{
    public class LanDiscoveryService : IDisposable
    {
        public const int DiscoveryPort = 19528;
        public const string ProtocolMagic = "LANCAST_DISCOVERY_V1";

        public event Action<List<DiscoveredDevice>> DevicesUpdated;

        private readonly string _deviceId = Guid.NewGuid().ToString("N").Substring(0, 12);
        private readonly object _devicesLock = new object();
        private readonly Dictionary<string, DiscoveredDevice> _devices = new Dictionary<string, DiscoveredDevice>();

        private UdpClient _listener;
        private Thread _listenThread;
        private Thread _beaconThread;
        private volatile bool _running;
        private volatile bool _hostBroadcasting;
        private volatile bool _disposed;

        private Func<DiscoveredDevice> _hostInfoProvider;

        public string DeviceId
        {
            get { return _deviceId; }
        }

        public void StartListener()
        {
            if (_running || _disposed) return;
            _running = true;

            try
            {
                _listener = new UdpClient();
                _listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _listener.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
                _listener.EnableBroadcast = true;

                _listenThread = new Thread(ListenLoop);
                _listenThread.IsBackground = true;
                _listenThread.Name = "LanCast-DiscoveryListen";
                _listenThread.Start();
            }
            catch
            {
                // Port may be in use on same machine; fallback to ephemeral client probe only
            }

            _beaconThread = new Thread(BeaconAndCleanupLoop);
            _beaconThread.IsBackground = true;
            _beaconThread.Name = "LanCast-DiscoveryBeacon";
            _beaconThread.Start();
        }

        public void SetHostBroadcasting(bool enabled, Func<DiscoveredDevice> infoProvider)
        {
            _hostInfoProvider = infoProvider;
            _hostBroadcasting = enabled;
            if (enabled)
            {
                SendHostBeacon();
            }
        }

        public void SendDiscoveryProbe()
        {
            try
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["magic"] = ProtocolMagic;
                payload["type"] = "probe";
                payload["from"] = _deviceId;
                byte[] bytes = Encoding.UTF8.GetBytes(JsonHelper.Serialize(payload));
                SendToBroadcastAddresses(bytes);
            }
            catch { }
        }

        public List<DiscoveredDevice> GetDevicesSnapshot()
        {
            lock (_devicesLock)
            {
                List<DiscoveredDevice> list = new List<DiscoveredDevice>(_devices.Values);
                list.Sort(delegate(DiscoveredDevice a, DiscoveredDevice b)
                {
                    return string.Compare(a.machineName, b.machineName, StringComparison.OrdinalIgnoreCase);
                });
                return list;
            }
        }

        public static List<string> GetLocalLanIPv4Addresses()
        {
            List<KeyValuePair<int, string>> scored = new List<KeyValuePair<int, string>>();
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    string desc = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
                    bool looksVirtual = desc.Contains("vethernet") || desc.Contains("wsl") ||
                                        desc.Contains("hyper-v") || desc.Contains("vmware") ||
                                        desc.Contains("virtualbox") || desc.Contains("docker") ||
                                        desc.Contains("tailscale") || desc.Contains("zerotier") ||
                                        desc.Contains("tap-") || desc.Contains("vpn");

                    IPInterfaceProperties props = nic.GetIPProperties();
                    bool hasGateway = props.GatewayAddresses != null && props.GatewayAddresses.Count > 0;

                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            string ip = ua.Address.ToString();
                            if (ip.StartsWith("169.254.")) continue;

                            int score = 0;
                            if (hasGateway) score += 100;
                            if (!looksVirtual) score += 50;
                            if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 25;
                            else if (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet) score += 20;
                            if (ip.StartsWith("192.168.")) score += 15;
                            else if (ip.StartsWith("10.")) score += 10;

                            bool exists = false;
                            for (int k = 0; k < scored.Count; k++)
                            {
                                if (scored[k].Value == ip) { exists = true; break; }
                            }
                            if (!exists)
                            {
                                scored.Add(new KeyValuePair<int, string>(score, ip));
                            }
                        }
                    }
                }
            }
            catch { }

            scored.Sort(delegate(KeyValuePair<int, string> a, KeyValuePair<int, string> b)
            {
                return b.Key.CompareTo(a.Key);
            });

            List<string> ips = new List<string>();
            for (int i = 0; i < scored.Count; i++)
            {
                ips.Add(scored[i].Value);
            }
            if (ips.Count == 0)
            {
                ips.Add("127.0.0.1");
            }
            return ips;
        }

        private void SendHostBeacon()
        {
            Func<DiscoveredDevice> provider = _hostInfoProvider;
            if (!_hostBroadcasting || provider == null) return;
            try
            {
                DiscoveredDevice info = provider();
                if (info == null) return;

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["magic"] = ProtocolMagic;
                payload["type"] = "beacon";
                payload["deviceId"] = _deviceId;
                payload["machineName"] = info.machineName;
                payload["port"] = info.port;
                payload["screenWidth"] = info.screenWidth;
                payload["screenHeight"] = info.screenHeight;
                payload["monitorCount"] = info.monitorCount;
                payload["requirePassword"] = info.requirePassword;
                payload["audioEnabled"] = info.audioEnabled;
                payload["version"] = "1.0";

                byte[] bytes = Encoding.UTF8.GetBytes(JsonHelper.Serialize(payload));
                SendToBroadcastAddresses(bytes);
            }
            catch { }
        }

        private void SendToBroadcastAddresses(byte[] bytes)
        {
            List<IPAddress> targets = new List<IPAddress>();
            targets.Add(IPAddress.Broadcast);
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation ua in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && ua.IPv4Mask != null)
                        {
                            byte[] ipB = ua.Address.GetAddressBytes();
                            byte[] maskB = ua.IPv4Mask.GetAddressBytes();
                            byte[] bcast = new byte[4];
                            for (int b = 0; b < 4; b++)
                            {
                                bcast[b] = (byte)(ipB[b] | (~maskB[b]));
                            }
                            IPAddress addr = new IPAddress(bcast);
                            if (!targets.Contains(addr)) targets.Add(addr);
                        }
                    }
                }
            }
            catch { }

            using (UdpClient sender = new UdpClient())
            {
                sender.EnableBroadcast = true;
                for (int i = 0; i < targets.Count; i++)
                {
                    try
                    {
                        sender.Send(bytes, bytes.Length, new IPEndPoint(targets[i], DiscoveryPort));
                    }
                    catch { }
                }
                // Also send to loopback for single-machine local testing
                try
                {
                    sender.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, DiscoveryPort));
                }
                catch { }
            }
        }

        private void ListenLoop()
        {
            while (_running && _listener != null)
            {
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _listener.Receive(ref remote);
                    if (data == null || data.Length == 0) continue;

                    string json = Encoding.UTF8.GetString(data);
                    Dictionary<string, object> dict = JsonHelper.DeserializeDict(json);
                    if (JsonHelper.GetString(dict, "magic", "") != ProtocolMagic) continue;

                    string msgType = JsonHelper.GetString(dict, "type", "");
                    if (msgType == "probe")
                    {
                        if (_hostBroadcasting)
                        {
                            SendHostBeacon();
                        }
                    }
                    else if (msgType == "beacon")
                    {
                        string devId = JsonHelper.GetString(dict, "deviceId", "");
                        if (string.IsNullOrEmpty(devId)) continue;

                        DiscoveredDevice dev = new DiscoveredDevice
                        {
                            deviceId = devId,
                            machineName = JsonHelper.GetString(dict, "machineName", remote.Address.ToString()),
                            ip = remote.Address.ToString(),
                            port = JsonHelper.GetInt(dict, "port", 19527),
                            screenWidth = JsonHelper.GetInt(dict, "screenWidth", 0),
                            screenHeight = JsonHelper.GetInt(dict, "screenHeight", 0),
                            monitorCount = JsonHelper.GetInt(dict, "monitorCount", 1),
                            requirePassword = JsonHelper.GetBool(dict, "requirePassword", false),
                            audioEnabled = JsonHelper.GetBool(dict, "audioEnabled", false),
                            version = JsonHelper.GetString(dict, "version", "1.0"),
                            LastSeenUtc = DateTime.UtcNow
                        };

                        string key = dev.deviceId + "@" + dev.ip + ":" + dev.port;
                        lock (_devicesLock)
                        {
                            _devices[key] = dev;
                        }
                        RaiseDevicesUpdated();
                    }
                }
                catch (SocketException)
                {
                    if (!_running) break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch { }
            }
        }

        private void BeaconAndCleanupLoop()
        {
            while (_running)
            {
                try
                {
                    if (_hostBroadcasting)
                    {
                        SendHostBeacon();
                    }

                    bool removed = false;
                    DateTime cutoff = DateTime.UtcNow.AddSeconds(-8);
                    lock (_devicesLock)
                    {
                        List<string> stale = new List<string>();
                        foreach (KeyValuePair<string, DiscoveredDevice> kv in _devices)
                        {
                            if (kv.Value.LastSeenUtc < cutoff)
                            {
                                stale.Add(kv.Key);
                            }
                        }
                        for (int i = 0; i < stale.Count; i++)
                        {
                            _devices.Remove(stale[i]);
                            removed = true;
                        }
                    }
                    if (removed)
                    {
                        RaiseDevicesUpdated();
                    }
                }
                catch { }

                for (int i = 0; i < 20 && _running; i++)
                {
                    Thread.Sleep(100);
                }
            }
        }

        private void RaiseDevicesUpdated()
        {
            Action<List<DiscoveredDevice>> h = DevicesUpdated;
            if (h != null)
            {
                h(GetDevicesSnapshot());
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _running = false;
            _hostBroadcasting = false;
            if (_listener != null)
            {
                try { _listener.Close(); } catch { }
                _listener = null;
            }
        }
    }
}
