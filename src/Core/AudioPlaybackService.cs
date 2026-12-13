using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using LanCast.Native;

namespace LanCast.Core
{
    // Low-latency WinMM waveOut PCM audio player for the Windows Desktop Viewer
    public class AudioPlaybackService : IDisposable
    {
        private class WaveBuffer : IDisposable
        {
            public IntPtr HeaderPtr;
            public IntPtr DataPtr;
            public int Capacity;

            public void Dispose()
            {
                if (HeaderPtr != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(HeaderPtr);
                    HeaderPtr = IntPtr.Zero;
                }
                if (DataPtr != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(DataPtr);
                    DataPtr = IntPtr.Zero;
                }
            }
        }

        private readonly object _lock = new object();
        private readonly Queue<WaveBuffer> _inFlight = new Queue<WaveBuffer>();
        private IntPtr _hWaveOut = IntPtr.Zero;
        private int _sampleRate;
        private int _channels;
        private bool _disposed;
        private bool _muted;

        public bool Muted
        {
            get { return _muted; }
            set { _muted = value; }
        }

        public void PlayPcm16(byte[] pcmBytes, int sampleRate, int channels)
        {
            if (_disposed || _muted || pcmBytes == null || pcmBytes.Length == 0)
            {
                return;
            }

            lock (_lock)
            {
                if (_disposed) return;

                if (_hWaveOut == IntPtr.Zero || _sampleRate != sampleRate || _channels != channels)
                {
                    CloseDeviceInternal();
                    if (!OpenDeviceInternal(sampleRate, channels))
                    {
                        return;
                    }
                }

                // Reclaim completed buffers
                ReclaimCompletedInternal();

                // Drop packet if audio queue is lagging behind (> 12 packets ~= 480ms)
                if (_inFlight.Count > 12)
                {
                    return;
                }

                WaveBuffer wb = new WaveBuffer();
                wb.Capacity = pcmBytes.Length;
                wb.DataPtr = Marshal.AllocHGlobal(pcmBytes.Length);
                Marshal.Copy(pcmBytes, 0, wb.DataPtr, pcmBytes.Length);

                WasapiNative.WAVEHDR hdr = new WasapiNative.WAVEHDR();
                hdr.lpData = wb.DataPtr;
                hdr.dwBufferLength = (uint)pcmBytes.Length;
                hdr.dwFlags = 0;

                int hdrSize = Marshal.SizeOf(typeof(WasapiNative.WAVEHDR));
                wb.HeaderPtr = Marshal.AllocHGlobal(hdrSize);
                Marshal.StructureToPtr(hdr, wb.HeaderPtr, false);

                if (WasapiNative.waveOutPrepareHeader(_hWaveOut, wb.HeaderPtr, hdrSize) != 0)
                {
                    wb.Dispose();
                    return;
                }

                if (WasapiNative.waveOutWrite(_hWaveOut, wb.HeaderPtr, hdrSize) != 0)
                {
                    WasapiNative.waveOutUnprepareHeader(_hWaveOut, wb.HeaderPtr, hdrSize);
                    wb.Dispose();
                    return;
                }

                _inFlight.Enqueue(wb);
            }
        }

        private bool OpenDeviceInternal(int sampleRate, int channels)
        {
            WasapiNative.WAVEFORMATEX wfx = new WasapiNative.WAVEFORMATEX();
            wfx.wFormatTag = WasapiNative.WAVE_FORMAT_PCM;
            wfx.nChannels = (ushort)channels;
            wfx.nSamplesPerSec = (uint)sampleRate;
            wfx.wBitsPerSample = 16;
            wfx.nBlockAlign = (ushort)(channels * 2);
            wfx.nAvgBytesPerSec = (uint)(sampleRate * wfx.nBlockAlign);
            wfx.cbSize = 0;

            IntPtr handle;
            int res = WasapiNative.waveOutOpen(
                out handle,
                WasapiNative.WAVE_MAPPER,
                ref wfx,
                IntPtr.Zero,
                IntPtr.Zero,
                WasapiNative.CALLBACK_NULL);

            if (res != 0 || handle == IntPtr.Zero)
            {
                return false;
            }

            _hWaveOut = handle;
            _sampleRate = sampleRate;
            _channels = channels;
            return true;
        }

        private void ReclaimCompletedInternal()
        {
            int hdrSize = Marshal.SizeOf(typeof(WasapiNative.WAVEHDR));
            while (_inFlight.Count > 0)
            {
                WaveBuffer top = _inFlight.Peek();
                WasapiNative.WAVEHDR hdr = (WasapiNative.WAVEHDR)Marshal.PtrToStructure(
                    top.HeaderPtr, typeof(WasapiNative.WAVEHDR));
                if ((hdr.dwFlags & WasapiNative.WHDR_DONE) == 0)
                {
                    break;
                }
                _inFlight.Dequeue();
                WasapiNative.waveOutUnprepareHeader(_hWaveOut, top.HeaderPtr, hdrSize);
                top.Dispose();
            }
        }

        private void CloseDeviceInternal()
        {
            if (_hWaveOut != IntPtr.Zero)
            {
                try { WasapiNative.waveOutReset(_hWaveOut); } catch { }
                int hdrSize = Marshal.SizeOf(typeof(WasapiNative.WAVEHDR));
                while (_inFlight.Count > 0)
                {
                    WaveBuffer wb = _inFlight.Dequeue();
                    try { WasapiNative.waveOutUnprepareHeader(_hWaveOut, wb.HeaderPtr, hdrSize); } catch { }
                    wb.Dispose();
                }
                try { WasapiNative.waveOutClose(_hWaveOut); } catch { }
                _hWaveOut = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                CloseDeviceInternal();
            }
        }
    }
}
