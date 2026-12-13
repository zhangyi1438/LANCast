using System;
using System.Runtime.InteropServices;
using System.Threading;
using LanCast.Native;

namespace LanCast.Core
{
    // Captures Windows system audio via WASAPI Loopback and outputs 24kHz Stereo 16-bit PCM packets
    public class AudioLoopbackService : IDisposable
    {
        public const int OutputSampleRate = 24000;
        public const int OutputChannels = 2;
        public const int OutputBitsPerSample = 16;

        public event Action<byte[], int, int> AudioPacketCaptured;
        public event Action<string> StatusChanged;

        private Thread _workerThread;
        private volatile bool _running;
        private volatile bool _disposed;

        public bool IsRunning
        {
            get { return _running; }
        }

        public void Start()
        {
            if (_running || _disposed) return;
            _running = true;
            _workerThread = new Thread(CaptureLoop);
            _workerThread.IsBackground = true;
            _workerThread.Name = "LanCast-AudioLoopback";
            _workerThread.SetApartmentState(ApartmentState.MTA);
            _workerThread.Start();
        }

        public void Stop()
        {
            _running = false;
            Thread t = _workerThread;
            _workerThread = null;
            if (t != null && t.IsAlive)
            {
                try { t.Join(1000); } catch { }
            }
        }

        private void CaptureLoop()
        {
            WasapiNative.IMMDeviceEnumerator enumerator = null;
            WasapiNative.IMMDevice device = null;
            WasapiNative.IAudioClient audioClient = null;
            WasapiNative.IAudioCaptureClient captureClient = null;
            IntPtr mixFormatPtr = IntPtr.Zero;

            try
            {
                Type enumType = Type.GetTypeFromCLSID(WasapiNative.CLSID_MMDeviceEnumerator);
                enumerator = (WasapiNative.IMMDeviceEnumerator)Activator.CreateInstance(enumType);

                int hr = enumerator.GetDefaultAudioEndpoint(
                    WasapiNative.EDataFlow.eRender,
                    WasapiNative.ERole.eConsole,
                    out device);
                if (hr != 0 || device == null)
                {
                    RaiseStatus("未检测到默认音频播放设备，音频同步已跳过");
                    return;
                }

                Guid iidAudioClient = WasapiNative.IID_IAudioClient;
                object audioClientObj;
                hr = device.Activate(ref iidAudioClient, WasapiNative.CLSCTX_ALL, IntPtr.Zero, out audioClientObj);
                if (hr != 0 || audioClientObj == null)
                {
                    RaiseStatus("初始化 WASAPI 音频客户端失败");
                    return;
                }
                audioClient = (WasapiNative.IAudioClient)audioClientObj;

                hr = audioClient.GetMixFormat(out mixFormatPtr);
                if (hr != 0 || mixFormatPtr == IntPtr.Zero)
                {
                    RaiseStatus("获取系统音频格式失败");
                    return;
                }

                WasapiNative.WAVEFORMATEX wfx = (WasapiNative.WAVEFORMATEX)Marshal.PtrToStructure(
                    mixFormatPtr, typeof(WasapiNative.WAVEFORMATEX));

                bool isFloat = (wfx.wFormatTag == WasapiNative.WAVE_FORMAT_IEEE_FLOAT);
                bool isPcm = (wfx.wFormatTag == WasapiNative.WAVE_FORMAT_PCM);
                if (wfx.wFormatTag == WasapiNative.WAVE_FORMAT_EXTENSIBLE)
                {
                    WasapiNative.WAVEFORMATEXTENSIBLE ext = (WasapiNative.WAVEFORMATEXTENSIBLE)Marshal.PtrToStructure(
                        mixFormatPtr, typeof(WasapiNative.WAVEFORMATEXTENSIBLE));
                    isFloat = (ext.SubFormat == WasapiNative.KSDATAFORMAT_SUBTYPE_IEEE_FLOAT);
                    isPcm = (ext.SubFormat == WasapiNative.KSDATAFORMAT_SUBTYPE_PCM);
                }

                // 200ms buffer in 100-nanosecond units
                long hnsBufferDuration = 2000000;
                hr = audioClient.Initialize(
                    WasapiNative.AUDCLNT_SHAREMODE_SHARED,
                    WasapiNative.AUDCLNT_STREAMFLAGS_LOOPBACK,
                    hnsBufferDuration,
                    0,
                    mixFormatPtr,
                    IntPtr.Zero);
                if (hr != 0)
                {
                    RaiseStatus(string.Format("启动系统音频回环失败 (HR=0x{0:X8})", hr));
                    return;
                }

                Guid iidCapture = WasapiNative.IID_IAudioCaptureClient;
                object captureObj;
                hr = audioClient.GetService(ref iidCapture, out captureObj);
                if (hr != 0 || captureObj == null)
                {
                    RaiseStatus("获取音频采集服务失败");
                    return;
                }
                captureClient = (WasapiNative.IAudioCaptureClient)captureObj;

                hr = audioClient.Start();
                if (hr != 0)
                {
                    RaiseStatus("启动音频流失败");
                    return;
                }

                int srcRate = (int)wfx.nSamplesPerSec;
                int srcChannels = wfx.nChannels;
                int srcBits = wfx.wBitsPerSample;
                int blockAlign = wfx.nBlockAlign;

                RaiseStatus(string.Format("系统音频回环已启动 ({0}Hz {1}ch -> 24kHz Stereo)", srcRate, srcChannels));

                // Accumulate ~40ms of 24kHz stereo PCM16 (960 frames * 4 bytes = 3840 bytes)
                const int targetPacketBytes = 3840;
                byte[] accum = new byte[targetPacketBytes * 2];
                int accumLen = 0;
                double resamplePos = 0.0;
                double ratio = (double)srcRate / OutputSampleRate;

                while (_running)
                {
                    uint packetLength;
                    hr = captureClient.GetNextPacketSize(out packetLength);
                    if (hr != 0)
                    {
                        Thread.Sleep(20);
                        continue;
                    }

                    if (packetLength == 0)
                    {
                        Thread.Sleep(10);
                        continue;
                    }

                    while (packetLength > 0 && _running)
                    {
                        IntPtr dataPtr;
                        uint numFrames;
                        uint flags;
                        ulong devPos;
                        ulong qpcPos;

                        hr = captureClient.GetBuffer(out dataPtr, out numFrames, out flags, out devPos, out qpcPos);
                        if (hr != 0) break;

                        try
                        {
                            bool isSilent = (flags & WasapiNative.AUDCLNT_BUFFERFLAGS_SILENT) != 0;
                            if (!isSilent && numFrames > 0 && dataPtr != IntPtr.Zero)
                            {
                                int rawBytes = (int)(numFrames * blockAlign);
                                byte[] raw = new byte[rawBytes];
                                Marshal.Copy(dataPtr, raw, 0, rawBytes);

                                bool hasSignal = false;
                                while (resamplePos < numFrames)
                                {
                                    int frameIdx = (int)resamplePos;
                                    int offset = frameIdx * blockAlign;
                                    float left = ReadSample(raw, offset, 0, srcChannels, srcBits, isFloat, isPcm);
                                    float right = srcChannels > 1
                                        ? ReadSample(raw, offset, 1, srcChannels, srcBits, isFloat, isPcm)
                                        : left;

                                    short sL = FloatToPcm16(left);
                                    short sR = FloatToPcm16(right);
                                    if (Math.Abs((int)sL) > 8 || Math.Abs((int)sR) > 8)
                                    {
                                        hasSignal = true;
                                    }

                                    if (accumLen + 4 <= accum.Length)
                                    {
                                        accum[accumLen++] = (byte)(sL & 0xFF);
                                        accum[accumLen++] = (byte)((sL >> 8) & 0xFF);
                                        accum[accumLen++] = (byte)(sR & 0xFF);
                                        accum[accumLen++] = (byte)((sR >> 8) & 0xFF);
                                    }

                                    resamplePos += ratio;

                                    if (accumLen >= targetPacketBytes)
                                    {
                                        if (hasSignal)
                                        {
                                            byte[] pkt = new byte[accumLen];
                                            Buffer.BlockCopy(accum, 0, pkt, 0, accumLen);
                                            Action<byte[], int, int> handler = AudioPacketCaptured;
                                            if (handler != null)
                                            {
                                                handler(pkt, OutputSampleRate, OutputChannels);
                                            }
                                        }
                                        accumLen = 0;
                                    }
                                }
                                resamplePos -= numFrames;
                                if (resamplePos < 0) resamplePos = 0;
                            }
                        }
                        finally
                        {
                            captureClient.ReleaseBuffer(numFrames);
                        }

                        hr = captureClient.GetNextPacketSize(out packetLength);
                        if (hr != 0) break;
                    }
                }
            }
            catch (Exception ex)
            {
                RaiseStatus("音频采集异常: " + ex.Message);
            }
            finally
            {
                try { if (audioClient != null) audioClient.Stop(); } catch { }
                if (mixFormatPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(mixFormatPtr);
                if (captureClient != null) Marshal.ReleaseComObject(captureClient);
                if (audioClient != null) Marshal.ReleaseComObject(audioClient);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }

        private static float ReadSample(byte[] raw, int frameOffset, int channel, int totalChannels, int bits, bool isFloat, bool isPcm)
        {
            int bytesPerSample = bits / 8;
            int idx = frameOffset + channel * bytesPerSample;
            if (idx + bytesPerSample > raw.Length) return 0f;

            if (isFloat && bits == 32)
            {
                return BitConverter.ToSingle(raw, idx);
            }
            if (isPcm && bits == 16)
            {
                return BitConverter.ToInt16(raw, idx) / 32768f;
            }
            if (isPcm && bits == 32)
            {
                return BitConverter.ToInt32(raw, idx) / 2147483648f;
            }
            if (isPcm && bits == 24)
            {
                int val = raw[idx] | (raw[idx + 1] << 8) | ((sbyte)raw[idx + 2] << 16);
                return val / 8388608f;
            }
            return 0f;
        }

        private static short FloatToPcm16(float sample)
        {
            if (sample > 1.0f) sample = 1.0f;
            if (sample < -1.0f) sample = -1.0f;
            return (short)(sample * 32767f);
        }

        private void RaiseStatus(string msg)
        {
            Action<string> h = StatusChanged;
            if (h != null) h(msg);
        }

        public void Dispose()
        {
            _disposed = true;
            Stop();
        }
    }
}
