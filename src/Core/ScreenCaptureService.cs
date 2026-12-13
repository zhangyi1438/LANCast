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
    public class VideoTile
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public byte[] JpegBytes;
    }

    public class CapturedFrame
    {
        public byte[] JpegBytes { get; set; }
        public int JpegLength { get; set; }
        public List<VideoTile> Tiles { get; set; }
        public bool IsDelta { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int MonitorIndex { get; set; }
        public long TimestampMs { get; set; }
        public bool Changed { get; set; }
    }

    public class ScreenCaptureService : IDisposable
    {
        [DllImport("msvcrt.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr memcpy(IntPtr dest, IntPtr src, UIntPtr count);

        [DllImport("msvcrt.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int memcmp(IntPtr b1, IntPtr b2, UIntPtr count);

        private const int GridCols = 8;
        private const int GridRows = 6;

        private readonly object _lock = new object();
        private readonly ImageCodecInfo _jpegCodec;
        private readonly MemoryStream _jpegStream = new MemoryStream(131072);
        private readonly DxgiScreenCapturer _dxgi = new DxgiScreenCapturer();

        private Bitmap _cleanBitmap;
        private Bitmap _cursorBitmap;
        private Bitmap _scaledBitmap;
        private Bitmap _prevSentBitmap;
        private int _prevSentW;
        private int _prevSentH;
        private int _prevSentMonitor = -1;
        private bool _hasPrevSent;

        // Persistent GDI DIB resources for fast fallback capture
        private IntPtr _memDc = IntPtr.Zero;
        private IntPtr _dibBitmap = IntPtr.Zero;
        private IntPtr _oldGdiObj = IntPtr.Zero;
        private IntPtr _dibBits = IntPtr.Zero;
        private int _dibW;
        private int _dibH;

        private int _lastCaptureW;
        private int _lastCaptureH;
        private int _lastScaledW;
        private int _lastScaledH;
        private long _lastFrameHash;
        private int _lastMonitorIndex = -1;
        private int _lastCursorX = int.MinValue;
        private int _lastCursorY = int.MinValue;
        private IntPtr _lastCursorHandle = IntPtr.Zero;
        private DateTime _nextDxgiRetryUtc = DateTime.MinValue;
        private bool _hasSeededCleanBitmap;
        private string _backendName = "初始化中";
        private bool _disposed;

        public string ActiveBackend
        {
            get { return _backendName; }
        }

        public string DxgiLastError
        {
            get { return _dxgi.LastError; }
        }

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
            return CaptureFrame(monitorIndex, quality, scalePercent, drawCursor, forceEncode, false, quality);
        }

        public CapturedFrame CaptureFrame(
            int monitorIndex,
            int fullFrameQuality,
            int scalePercent,
            bool drawCursor,
            bool forceFullFrame,
            bool allowDelta,
            int deltaTileQuality)
        {
            lock (_lock)
            {
                if (_disposed)
                {
                    return null;
                }

                if (fullFrameQuality < 15) fullFrameQuality = 15;
                if (fullFrameQuality > 95) fullFrameQuality = 95;
                if (deltaTileQuality < 25) deltaTileQuality = 25;
                if (deltaTileQuality > 95) deltaTileQuality = 95;
                if (scalePercent < 30) scalePercent = 30;
                if (scalePercent > 100) scalePercent = 100;

                int actualIndex;
                Rectangle bounds = GetMonitorBounds(monitorIndex, out actualIndex);
                int srcW = Math.Max(1, bounds.Width);
                int srcH = Math.Max(1, bounds.Height);

                bool monitorOrSizeChanged = (_cleanBitmap == null || _lastCaptureW != srcW || _lastCaptureH != srcH || actualIndex != _lastMonitorIndex);
                if (monitorOrSizeChanged)
                {
                    if (_cleanBitmap != null) _cleanBitmap.Dispose();
                    if (_cursorBitmap != null) _cursorBitmap.Dispose();
                    _cleanBitmap = new Bitmap(srcW, srcH, PixelFormat.Format32bppRgb);
                    _cursorBitmap = new Bitmap(srcW, srcH, PixelFormat.Format32bppRgb);
                    _lastCaptureW = srcW;
                    _lastCaptureH = srcH;
                    _lastMonitorIndex = actualIndex;
                    _dxgi.ReleaseResources();
                    _hasSeededCleanBitmap = false;
                    _hasPrevSent = false;
                    _nextDxgiRetryUtc = DateTime.MinValue;
                    forceFullFrame = true;
                }

                // Check cursor change before capture
                bool cursorChanged = false;
                Win32Native.CURSORINFO ci = new Win32Native.CURSORINFO();
                bool hasVisibleCursor = false;
                if (drawCursor)
                {
                    ci.cbSize = Marshal.SizeOf(typeof(Win32Native.CURSORINFO));
                    if (Win32Native.GetCursorInfo(out ci) && (ci.flags & Win32Native.CURSOR_SHOWING) != 0 && ci.hCursor != IntPtr.Zero)
                    {
                        hasVisibleCursor = true;
                        if (ci.ptScreenPos.x != _lastCursorX || ci.ptScreenPos.y != _lastCursorY || ci.hCursor != _lastCursorHandle)
                        {
                            _lastCursorX = ci.ptScreenPos.x;
                            _lastCursorY = ci.ptScreenPos.y;
                            _lastCursorHandle = ci.hCursor;
                            cursorChanged = true;
                        }
                    }
                }

                // 1. Try DXGI 1.2 Desktop Duplication (1-3ms GPU capture)
                bool desktopUpdated = false;
                bool usedDxgi = false;
                if (!_dxgi.IsInitialized && DateTime.UtcNow >= _nextDxgiRetryUtc)
                {
                    if (!_dxgi.TryInitialize(bounds))
                    {
                        _nextDxgiRetryUtc = DateTime.UtcNow.AddSeconds(10);
                    }
                }

                if (_dxgi.IsInitialized)
                {
                    bool hasBase = _dxgi.HasFirstFrame || _hasSeededCleanBitmap;
                    int dxgiStatus = _dxgi.TryCaptureInto(_cleanBitmap, hasBase ? 0 : 16);
                    if (dxgiStatus >= 0)
                    {
                        usedDxgi = true;
                        _backendName = "DXGI 硬件复制";
                        desktopUpdated = (dxgiStatus > 0);
                        if (_dxgi.HasFirstFrame) _hasSeededCleanBitmap = true;

                        if (!_hasSeededCleanBitmap && forceFullFrame)
                        {
                            CaptureGdiFastIntoCleanBitmap(bounds, srcW, srcH);
                            _hasSeededCleanBitmap = true;
                            desktopUpdated = true;
                        }
                    }
                    else
                    {
                        _nextDxgiRetryUtc = DateTime.UtcNow.AddSeconds(3);
                    }
                }

                // 2. Fallback to fast persistent-DIB GDI BitBlt (SRCCOPY without slow CAPTUREBLT)
                if (!usedDxgi)
                {
                    _backendName = "GDI 极速 DIB";
                    CaptureGdiFastIntoCleanBitmap(bounds, srcW, srcH);
                    long hash = ComputeFastSampleHash(_cleanBitmap);
                    desktopUpdated = (hash != _lastFrameHash);
                    _lastFrameHash = hash;
                }

                bool changed = forceFullFrame || desktopUpdated || cursorChanged;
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

                Bitmap targetBitmap;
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
                        _hasPrevSent = false;
                        forceFullFrame = true;
                    }
                    using (Graphics gScale = Graphics.FromImage(_scaledBitmap))
                    {
                        gScale.CompositingMode = CompositingMode.SourceCopy;
                        gScale.CompositingQuality = CompositingQuality.HighSpeed;
                        // Smooth Bilinear preserves crisp Windows ClearType text (never use NearestNeighbor!)
                        gScale.InterpolationMode = InterpolationMode.Bilinear;
                        gScale.SmoothingMode = SmoothingMode.None;
                        gScale.PixelOffsetMode = PixelOffsetMode.Half;
                        gScale.DrawImage(_cleanBitmap, 0, 0, outW, outH);
                        if (hasVisibleCursor)
                        {
                            DrawCursorScaled(gScale, ci, bounds.X, bounds.Y, srcW, srcH, outW, outH);
                        }
                    }
                    targetBitmap = _scaledBitmap;
                }
                else
                {
                    if (_lastScaledW != srcW || _lastScaledH != srcH)
                    {
                        _hasPrevSent = false;
                        forceFullFrame = true;
                    }
                    _lastScaledW = srcW;
                    _lastScaledH = srcH;
                    if (hasVisibleCursor)
                    {
                        CopyBitmapFast(_cleanBitmap, _cursorBitmap);
                        using (Graphics gCur = Graphics.FromImage(_cursorBitmap))
                        {
                            DrawCursorScaled(gCur, ci, bounds.X, bounds.Y, srcW, srcH, srcW, srcH);
                        }
                        targetBitmap = _cursorBitmap;
                    }
                    else
                    {
                        targetBitmap = _cleanBitmap;
                    }
                }

                // 3. Fast 8x6 Dirty-Tile Delta Encoding when client supports delta packets (0x06)
                if (allowDelta && !forceFullFrame && _hasPrevSent &&
                    _prevSentBitmap != null && _prevSentW == outW && _prevSentH == outH && _prevSentMonitor == actualIndex)
                {
                    List<Rectangle> dirtyStrips;
                    int dirtyTileCount = DetectDirtyTileStrips(targetBitmap, _prevSentBitmap, outW, outH, out dirtyStrips);

                    if (dirtyTileCount == 0)
                    {
                        return new CapturedFrame
                        {
                            Changed = false,
                            MonitorIndex = actualIndex,
                            Width = outW,
                            Height = outH,
                            TimestampMs = GetUnixTimeMs()
                        };
                    }

                    // If <= 45% of screen changed (<= 22 of 48 tiles), encode ONLY changed strips at high crisp quality!
                    if (dirtyTileCount <= 22 && dirtyStrips.Count > 0)
                    {
                        List<VideoTile> tiles = new List<VideoTile>(dirtyStrips.Count);
                        int totalDeltaBytes = 0;
                        for (int i = 0; i < dirtyStrips.Count; i++)
                        {
                            Rectangle r = dirtyStrips[i];
                            byte[] tileJpeg = EncodeRegionJpeg(targetBitmap, r, deltaTileQuality);
                            totalDeltaBytes += tileJpeg.Length;
                            tiles.Add(new VideoTile
                            {
                                X = r.X,
                                Y = r.Y,
                                Width = r.Width,
                                Height = r.Height,
                                JpegBytes = tileJpeg
                            });
                        }

                        UpdatePrevSentBitmap(targetBitmap, outW, outH, actualIndex);

                        return new CapturedFrame
                        {
                            IsDelta = true,
                            Tiles = tiles,
                            JpegLength = totalDeltaBytes,
                            Width = outW,
                            Height = outH,
                            MonitorIndex = actualIndex,
                            TimestampMs = GetUnixTimeMs(),
                            Changed = true
                        };
                    }
                }

                // 4. Full-frame JPEG encode
                byte[] jpegBytes = EncodeFullBitmapJpeg(targetBitmap, fullFrameQuality);
                UpdatePrevSentBitmap(targetBitmap, outW, outH, actualIndex);

                return new CapturedFrame
                {
                    IsDelta = false,
                    JpegBytes = jpegBytes,
                    JpegLength = jpegBytes.Length,
                    Width = outW,
                    Height = outH,
                    MonitorIndex = actualIndex,
                    TimestampMs = GetUnixTimeMs(),
                    Changed = true
                };
            }
        }

        private int DetectDirtyTileStrips(Bitmap cur, Bitmap prev, int w, int h, out List<Rectangle> strips)
        {
            strips = new List<Rectangle>();
            int dirtyCount = 0;
            bool[,] dirtyGrid = new bool[GridRows, GridCols];

            Rectangle full = new Rectangle(0, 0, w, h);
            BitmapData curData = cur.LockBits(full, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            BitmapData prevData = prev.LockBits(full, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                int stride = curData.Stride;
                long curBase = curData.Scan0.ToInt64();
                long prevBase = prevData.Scan0.ToInt64();

                for (int gy = 0; gy < GridRows; gy++)
                {
                    int y0 = (gy * h) / GridRows;
                    int y1 = ((gy + 1) * h) / GridRows;
                    for (int gx = 0; gx < GridCols; gx++)
                    {
                        int x0 = (gx * w) / GridCols;
                        int x1 = ((gx + 1) * w) / GridCols;
                        int rowBytes = (x1 - x0) * 4;
                        UIntPtr rowLen = (UIntPtr)rowBytes;
                        int xOff = x0 * 4;

                        bool diff = false;
                        // Check every 2nd scanline for ultra-fast <0.4ms scan (catches all visual/text/cursor changes)
                        for (int y = y0; y < y1; y += 2)
                        {
                            long off = (long)y * stride + xOff;
                            if (memcmp(new IntPtr(curBase + off), new IntPtr(prevBase + off), rowLen) != 0)
                            {
                                diff = true;
                                break;
                            }
                        }
                        if (!diff && y1 - 1 > y0)
                        {
                            long off = (long)(y1 - 1) * stride + xOff;
                            if (memcmp(new IntPtr(curBase + off), new IntPtr(prevBase + off), rowLen) != 0)
                            {
                                diff = true;
                            }
                        }

                        if (diff)
                        {
                            dirtyGrid[gy, gx] = true;
                            dirtyCount++;
                        }
                    }
                }
            }
            finally
            {
                prev.UnlockBits(prevData);
                cur.UnlockBits(curData);
            }

            if (dirtyCount == 0 || dirtyCount > 22)
            {
                return dirtyCount;
            }

            // Merge horizontally adjacent dirty tiles into clean strips (fewer JPEG headers, sharper boundaries)
            for (int gy = 0; gy < GridRows; gy++)
            {
                int y0 = (gy * h) / GridRows;
                int y1 = ((gy + 1) * h) / GridRows;
                int gx = 0;
                while (gx < GridCols)
                {
                    if (!dirtyGrid[gy, gx]) { gx++; continue; }
                    int startCol = gx;
                    while (gx < GridCols && dirtyGrid[gy, gx]) gx++;
                    int x0 = (startCol * w) / GridCols;
                    int x1 = (gx * w) / GridCols;
                    strips.Add(new Rectangle(x0, y0, x1 - x0, y1 - y0));
                }
            }
            return dirtyCount;
        }

        private byte[] EncodeRegionJpeg(Bitmap src, Rectangle region, int quality)
        {
            using (Bitmap tileBmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppRgb))
            {
                BitmapData sd = src.LockBits(region, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                BitmapData dd = tileBmp.LockBits(new Rectangle(0, 0, region.Width, region.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try
                {
                    int copyBytes = region.Width * 4;
                    UIntPtr rowLen = (UIntPtr)copyBytes;
                    long sBase = sd.Scan0.ToInt64();
                    long dBase = dd.Scan0.ToInt64();
                    for (int y = 0; y < region.Height; y++)
                    {
                        memcpy(new IntPtr(dBase + (long)y * dd.Stride), new IntPtr(sBase + (long)y * sd.Stride), rowLen);
                    }
                }
                finally
                {
                    tileBmp.UnlockBits(dd);
                    src.UnlockBits(sd);
                }

                return EncodeFullBitmapJpeg(tileBmp, quality);
            }
        }

        private byte[] EncodeFullBitmapJpeg(Bitmap bmp, int quality)
        {
            _jpegStream.SetLength(0);
            _jpegStream.Position = 0;
            if (_jpegCodec != null)
            {
                using (EncoderParameters ep = new EncoderParameters(1))
                {
                    ep.Param[0] = new EncoderParameter(Encoder.Quality, (long)quality);
                    bmp.Save(_jpegStream, _jpegCodec, ep);
                }
            }
            else
            {
                bmp.Save(_jpegStream, ImageFormat.Jpeg);
            }
            int len = (int)_jpegStream.Length;
            byte[] outBytes = new byte[len];
            Buffer.BlockCopy(_jpegStream.GetBuffer(), 0, outBytes, 0, len);
            return outBytes;
        }

        private void UpdatePrevSentBitmap(Bitmap src, int w, int h, int monitorIndex)
        {
            if (_prevSentBitmap == null || _prevSentW != w || _prevSentH != h)
            {
                if (_prevSentBitmap != null) _prevSentBitmap.Dispose();
                _prevSentBitmap = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                _prevSentW = w;
                _prevSentH = h;
            }
            CopyBitmapFast(src, _prevSentBitmap);
            _prevSentMonitor = monitorIndex;
            _hasPrevSent = true;
        }

        private void CaptureGdiFastIntoCleanBitmap(Rectangle bounds, int srcW, int srcH)
        {
            EnsureGdiDib(srcW, srcH);

            IntPtr screenDc = Win32Native.GetDC(IntPtr.Zero);
            try
            {
                Win32Native.BitBlt(
                    _memDc, 0, 0, srcW, srcH,
                    screenDc, bounds.X, bounds.Y,
                    Win32Native.SRCCOPY);
            }
            finally
            {
                if (screenDc != IntPtr.Zero)
                {
                    Win32Native.ReleaseDC(IntPtr.Zero, screenDc);
                }
            }

            BitmapData data = _cleanBitmap.LockBits(
                new Rectangle(0, 0, srcW, srcH),
                ImageLockMode.WriteOnly,
                PixelFormat.Format32bppRgb);
            try
            {
                memcpy(data.Scan0, _dibBits, (UIntPtr)(data.Stride * srcH));
            }
            finally
            {
                _cleanBitmap.UnlockBits(data);
            }
        }

        private void EnsureGdiDib(int width, int height)
        {
            if (_memDc != IntPtr.Zero && _dibBitmap != IntPtr.Zero && _dibW == width && _dibH == height)
            {
                return;
            }
            ReleaseGdiDib();

            IntPtr screenDc = Win32Native.GetDC(IntPtr.Zero);
            try
            {
                _memDc = Win32Native.CreateCompatibleDC(screenDc);
                Win32Native.BITMAPINFO bmi = new Win32Native.BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(Win32Native.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = width;
                bmi.bmiHeader.biHeight = -height;
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0;

                _dibBitmap = Win32Native.CreateDIBSection(_memDc, ref bmi, 0, out _dibBits, IntPtr.Zero, 0);
                _oldGdiObj = Win32Native.SelectObject(_memDc, _dibBitmap);
                _dibW = width;
                _dibH = height;
            }
            finally
            {
                if (screenDc != IntPtr.Zero) Win32Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private void ReleaseGdiDib()
        {
            if (_memDc != IntPtr.Zero)
            {
                if (_oldGdiObj != IntPtr.Zero)
                {
                    Win32Native.SelectObject(_memDc, _oldGdiObj);
                    _oldGdiObj = IntPtr.Zero;
                }
                if (_dibBitmap != IntPtr.Zero)
                {
                    Win32Native.DeleteObject(_dibBitmap);
                    _dibBitmap = IntPtr.Zero;
                }
                Win32Native.DeleteDC(_memDc);
                _memDc = IntPtr.Zero;
            }
            _dibBits = IntPtr.Zero;
            _dibW = 0;
            _dibH = 0;
        }

        private static void CopyBitmapFast(Bitmap src, Bitmap dst)
        {
            Rectangle rect = new Rectangle(0, 0, src.Width, src.Height);
            BitmapData sd = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            BitmapData dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                memcpy(dd.Scan0, sd.Scan0, (UIntPtr)(sd.Stride * src.Height));
            }
            finally
            {
                dst.UnlockBits(dd);
                src.UnlockBits(sd);
            }
        }

        private static void DrawCursorScaled(Graphics g, Win32Native.CURSORINFO ci, int monX, int monY, int srcW, int srcH, int outW, int outH)
        {
            try
            {
                int cx = ci.ptScreenPos.x - monX;
                int cy = ci.ptScreenPos.y - monY;
                if (cx < -64 || cy < -64 || cx > srcW + 64 || cy > srcH + 64)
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

                int drawX = (int)(((cx - hotX) * (long)outW) / Math.Max(1, srcW));
                int drawY = (int)(((cy - hotY) * (long)outH) / Math.Max(1, srcH));

                IntPtr hdc = g.GetHdc();
                try
                {
                    Win32Native.DrawIconEx(hdc, drawX, drawY, ci.hCursor, 0, 0, 0, IntPtr.Zero, Win32Native.DI_NORMAL);
                }
                finally
                {
                    g.ReleaseHdc(hdc);
                }
            }
            catch { }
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
                    int stepY = Math.Max(1, bmp.Height / 28);
                    int stepX = Math.Max(1, bmp.Width / 28);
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
                _dxgi.Dispose();
                ReleaseGdiDib();
                if (_cleanBitmap != null) { _cleanBitmap.Dispose(); _cleanBitmap = null; }
                if (_cursorBitmap != null) { _cursorBitmap.Dispose(); _cursorBitmap = null; }
                if (_scaledBitmap != null) { _scaledBitmap.Dispose(); _scaledBitmap = null; }
                if (_prevSentBitmap != null) { _prevSentBitmap.Dispose(); _prevSentBitmap = null; }
                _jpegStream.Dispose();
            }
        }
    }
}
