using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using LanCast.Models;
using LanCast.Native;

namespace LanCast.Core
{
    public class CapturedFrame
    {
        public byte[] JpegBytes { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int MonitorIndex { get; set; }
        public long TimestampMs { get; set; }
        public bool Changed { get; set; }
    }

    public class ScreenCaptureService : IDisposable
    {
        private readonly object _lock = new object();
        private readonly ImageCodecInfo _jpegCodec;
        private Bitmap _captureBitmap;
        private Bitmap _scaledBitmap;
        private int _lastCaptureW;
        private int _lastCaptureH;
        private int _lastScaledW;
        private int _lastScaledH;
        private long _lastFrameHash;
        private int _lastMonitorIndex = -1;
        private bool _disposed;

        public ScreenCaptureService()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid)
                {
                    _jpegCodec = codecs[i];
                    break;
                }
            }
        }

        public static List<MonitorInfo> GetMonitors()
        {
            List<MonitorInfo> list = new List<MonitorInfo>();
            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                Screen s = screens[i];
                list.Add(new MonitorInfo
                {
                    index = i,
                    name = string.Format("显示器 {0} ({1}x{2}){3}",
                        i + 1,
                        s.Bounds.Width,
                        s.Bounds.Height,
                        s.Primary ? " [主屏]" : ""),
                    x = s.Bounds.X,
                    y = s.Bounds.Y,
                    width = s.Bounds.Width,
                    height = s.Bounds.Height,
                    isPrimary = s.Primary
                });
            }
            return list;
        }

        public static Rectangle GetMonitorBounds(int monitorIndex, out int actualIndex)
        {
            Screen[] screens = Screen.AllScreens;
            if (screens.Length == 0)
            {
                actualIndex = 0;
                return new Rectangle(0, 0, 1280, 720);
            }
            if (monitorIndex < 0 || monitorIndex >= screens.Length)
            {
                actualIndex = 0;
            }
            else
            {
                actualIndex = monitorIndex;
            }
            return screens[actualIndex].Bounds;
        }

        public CapturedFrame CaptureJpeg(int monitorIndex, int quality, int scalePercent, bool drawCursor, bool forceEncode)
        {
            lock (_lock)
            {
                if (_disposed)
                {
                    return null;
                }

                if (quality < 10) quality = 10;
                if (quality > 95) quality = 95;
                if (scalePercent < 30) scalePercent = 30;
                if (scalePercent > 100) scalePercent = 100;

                int actualIndex;
                Rectangle bounds = GetMonitorBounds(monitorIndex, out actualIndex);
                int srcW = Math.Max(1, bounds.Width);
                int srcH = Math.Max(1, bounds.Height);

                if (_captureBitmap == null || _lastCaptureW != srcW || _lastCaptureH != srcH)
                {
                    if (_captureBitmap != null) _captureBitmap.Dispose();
                    _captureBitmap = new Bitmap(srcW, srcH, PixelFormat.Format32bppRgb);
                    _lastCaptureW = srcW;
                    _lastCaptureH = srcH;
                    forceEncode = true;
                }

                // Fast GDI BitBlt from desktop window DC
                IntPtr desktopWnd = Win32Native.GetDesktopWindow();
                IntPtr desktopDc = Win32Native.GetWindowDC(desktopWnd);
                try
                {
                    using (Graphics g = Graphics.FromImage(_captureBitmap))
                    {
                        IntPtr destDc = g.GetHdc();
                        try
                        {
                            Win32Native.BitBlt(
                                destDc, 0, 0, srcW, srcH,
                                desktopDc, bounds.X, bounds.Y,
                                Win32Native.SRCCOPY | Win32Native.CAPTUREBLT);
                        }
                        finally
                        {
                            g.ReleaseHdc(destDc);
                        }

                        if (drawCursor)
                        {
                            DrawCursorOnGraphics(g, bounds.X, bounds.Y, srcW, srcH);
                        }
                    }
                }
                finally
                {
                    if (desktopDc != IntPtr.Zero)
                    {
                        Win32Native.ReleaseDC(desktopWnd, desktopDc);
                    }
                }

                // Quick sample hash across captured pixels to detect static screen
                long hash = ComputeFastSampleHash(_captureBitmap);
                bool changed = forceEncode || (actualIndex != _lastMonitorIndex) || (hash != _lastFrameHash);
                _lastFrameHash = hash;
                _lastMonitorIndex = actualIndex;

                if (!changed)
                {
                    return new CapturedFrame
                    {
                        Changed = false,
                        MonitorIndex = actualIndex,
                        Width = _lastScaledW > 0 ? _lastScaledW : srcW,
                        Height = _lastScaledH > 0 ? _lastScaledH : srcH,
                        TimestampMs = GetUnixTimeMs()
                    };
                }

                Bitmap targetBitmap = _captureBitmap;
                int outW = srcW;
                int outH = srcH;

                if (scalePercent < 100)
                {
                    outW = Math.Max(160, (srcW * scalePercent) / 100);
                    outH = Math.Max(90, (srcH * scalePercent) / 100);
                    if (_scaledBitmap == null || _lastScaledW != outW || _lastScaledH != outH)
                    {
                        if (_scaledBitmap != null) _scaledBitmap.Dispose();
                        _scaledBitmap = new Bitmap(outW, outH, PixelFormat.Format32bppRgb);
                        _lastScaledW = outW;
                        _lastScaledH = outH;
                    }
                    using (Graphics gScale = Graphics.FromImage(_scaledBitmap))
                    {
                        gScale.CompositingMode = CompositingMode.SourceCopy;
                        gScale.CompositingQuality = CompositingQuality.HighSpeed;
                        gScale.InterpolationMode = InterpolationMode.Bilinear;
                        gScale.SmoothingMode = SmoothingMode.None;
                        gScale.PixelOffsetMode = PixelOffsetMode.HighSpeed;
                        gScale.DrawImage(_captureBitmap, 0, 0, outW, outH);
                    }
                    targetBitmap = _scaledBitmap;
                }
                else
                {
                    _lastScaledW = srcW;
                    _lastScaledH = srcH;
                }

                byte[] jpegBytes;
                using (MemoryStream ms = new MemoryStream(65536))
                {
                    if (_jpegCodec != null)
                    {
                        using (EncoderParameters ep = new EncoderParameters(1))
                        {
                            ep.Param[0] = new EncoderParameter(Encoder.Quality, (long)quality);
                            targetBitmap.Save(ms, _jpegCodec, ep);
                        }
                    }
                    else
                    {
                        targetBitmap.Save(ms, ImageFormat.Jpeg);
                    }
                    jpegBytes = ms.ToArray();
                }

                return new CapturedFrame
                {
                    JpegBytes = jpegBytes,
                    Width = outW,
                    Height = outH,
                    MonitorIndex = actualIndex,
                    TimestampMs = GetUnixTimeMs(),
                    Changed = true
                };
            }
        }

        private static void DrawCursorOnGraphics(Graphics g, int monX, int monY, int monW, int monH)
        {
            try
            {
                Win32Native.CURSORINFO ci = new Win32Native.CURSORINFO();
                ci.cbSize = Marshal.SizeOf(typeof(Win32Native.CURSORINFO));
                if (!Win32Native.GetCursorInfo(out ci))
                {
                    return;
                }
                if ((ci.flags & Win32Native.CURSOR_SHOWING) == 0 || ci.hCursor == IntPtr.Zero)
                {
                    return;
                }

                int cx = ci.ptScreenPos.x - monX;
                int cy = ci.ptScreenPos.y - monY;
                if (cx < -64 || cy < -64 || cx > monW + 64 || cy > monH + 64)
                {
                    return;
                }

                Win32Native.ICONINFO ii;
                int hotX = 0;
                int hotY = 0;
                if (Win32Native.GetIconInfo(ci.hCursor, out ii))
                {
                    hotX = ii.xHotspot;
                    hotY = ii.yHotspot;
                    if (ii.hbmMask != IntPtr.Zero) Win32Native.DeleteObject(ii.hbmMask);
                    if (ii.hbmColor != IntPtr.Zero) Win32Native.DeleteObject(ii.hbmColor);
                }

                IntPtr hdc = g.GetHdc();
                try
                {
                    Win32Native.DrawIconEx(hdc, cx - hotX, cy - hotY, ci.hCursor, 0, 0, 0, IntPtr.Zero, Win32Native.DI_NORMAL);
                }
                finally
                {
                    g.ReleaseHdc(hdc);
                }
            }
            catch
            {
                // Ignore transient cursor errors (e.g. UAC secure desktop)
            }
        }

        private static long ComputeFastSampleHash(Bitmap bmp)
        {
            BitmapData data = bmp.LockBits(
                new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppRgb);
            try
            {
                unchecked
                {
                    long hash = 1469598103934665603L;
                    int stride = data.Stride;
                    int stepY = Math.Max(1, bmp.Height / 32);
                    int stepX = Math.Max(1, bmp.Width / 32);
                    IntPtr scan0 = data.Scan0;
                    for (int y = 0; y < bmp.Height; y += stepY)
                    {
                        int rowOffset = y * stride;
                        for (int x = 0; x < bmp.Width; x += stepX)
                        {
                            int pixel = Marshal.ReadInt32(scan0, rowOffset + x * 4);
                            hash ^= (uint)pixel;
                            hash *= 1099511628211L;
                        }
                    }
                    return hash;
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        public static long GetUnixTimeMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                if (_captureBitmap != null)
                {
                    _captureBitmap.Dispose();
                    _captureBitmap = null;
                }
                if (_scaledBitmap != null)
                {
                    _scaledBitmap.Dispose();
                    _scaledBitmap = null;
                }
            }
        }
    }
}
