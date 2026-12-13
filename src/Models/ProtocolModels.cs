using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace LanCast.Models
{
    public static class JsonHelper
    {
        public static string Serialize(object obj)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer.Serialize(obj);
        }

        public static Dictionary<string, object> DeserializeDict(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new Dictionary<string, object>();
            }
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            object result = serializer.DeserializeObject(json);
            Dictionary<string, object> dict = result as Dictionary<string, object>;
            return dict ?? new Dictionary<string, object>();
        }

        public static T Deserialize<T>(string json) where T : class, new()
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new T();
            }
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            T result = serializer.Deserialize<T>(json);
            return result ?? new T();
        }

        public static string GetString(Dictionary<string, object> dict, string key, string defaultValue)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val);
            }
            return defaultValue;
        }

        public static int GetInt(Dictionary<string, object> dict, string key, int defaultValue)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                try { return Convert.ToInt32(val); }
                catch { return defaultValue; }
            }
            return defaultValue;
        }

        public static long GetLong(Dictionary<string, object> dict, string key, long defaultValue)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                try { return Convert.ToInt64(val); }
                catch { return defaultValue; }
            }
            return defaultValue;
        }

        public static double GetDouble(Dictionary<string, object> dict, string key, double defaultValue)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                try { return Convert.ToDouble(val); }
                catch { return defaultValue; }
            }
            return defaultValue;
        }

        public static bool GetBool(Dictionary<string, object> dict, string key, bool defaultValue)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                try { return Convert.ToBoolean(val); }
                catch { return defaultValue; }
            }
            return defaultValue;
        }
    }

    public class MonitorInfo
    {
        public int index { get; set; }
        public string name { get; set; }
        public int x { get; set; }
        public int y { get; set; }
        public int width { get; set; }
        public int height { get; set; }
        public bool isPrimary { get; set; }
    }

    public class DiscoveredDevice
    {
        public string deviceId { get; set; }
        public string machineName { get; set; }
        public string ip { get; set; }
        public int port { get; set; }
        public int screenWidth { get; set; }
        public int screenHeight { get; set; }
        public int monitorCount { get; set; }
        public bool requirePassword { get; set; }
        public bool requireApproval { get; set; }
        public bool audioEnabled { get; set; }
        public string version { get; set; }
        public DateTime LastSeenUtc { get; set; }
    }

    public class SharedFileItem
    {
        public string name { get; set; }
        public long size { get; set; }
        public string modified { get; set; }
    }

    public class HostConfig
    {
        public int Port { get; set; }
        public string Password { get; set; }
        public bool RequirePassword { get; set; }
        public bool RequireApproval { get; set; }
        public bool AllowRemoteControl { get; set; }
        public bool EnableAudio { get; set; }
        public bool EnableClipboardSync { get; set; }
        public bool EnableFileTransfer { get; set; }
        public bool ShowCursor { get; set; }
        public int DefaultMonitorIndex { get; set; }
        public int DefaultQuality { get; set; }
        public int DefaultFps { get; set; }
        public int DefaultScalePercent { get; set; }
        public string SharedFolder { get; set; }

        public HostConfig()
        {
            Port = 19527;
            Password = GeneratePin();
            RequirePassword = true;
            RequireApproval = true;
            AllowRemoteControl = true;
            EnableAudio = true;
            EnableClipboardSync = true;
            EnableFileTransfer = true;
            ShowCursor = true;
            DefaultMonitorIndex = 0;
            DefaultQuality = 72;
            DefaultFps = 25;
            DefaultScalePercent = 100;
            SharedFolder = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SharedFiles");
        }

        public static string GeneratePin()
        {
            byte[] buf = new byte[4];
            using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider())
            {
                rng.GetBytes(buf);
            }
            uint val = BitConverter.ToUInt32(buf, 0) % 900000 + 100000;
            return val.ToString();
        }
    }

    public enum ApprovalDecision
    {
        Deny = 0,
        ViewOnly = 1,
        FullControl = 2
    }

    public class ClientSessionInfo
    {
        public string SessionId { get; set; }
        public string RemoteIp { get; set; }
        public string ClientName { get; set; }
        public string ClientType { get; set; }
        public bool CanControl { get; set; }
        public DateTime ConnectedAt { get; set; }
        public int MonitorIndex { get; set; }
        public int Quality { get; set; }
        public int TargetFps { get; set; }
        public int ScalePercent { get; set; }
        public bool AudioEnabled { get; set; }
    }
}
