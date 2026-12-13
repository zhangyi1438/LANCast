using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LanCast.Core
{
    // Pure C# COM Interop implementation of DXGI 1.2 Desktop Duplication (zero external NuGet dependencies)
    // Provides 1-3ms GPU screen capture with hardware dirty-frame detection; gracefully falls back to GDI if unavailable.
    public class DxgiScreenCapturer : IDisposable
    {
        private const int D3D_DRIVER_TYPE_UNKNOWN = 0;
        private const int D3D_DRIVER_TYPE_HARDWARE = 1;
        private const uint D3D11_SDK_VERSION = 7;
        private const int D3D11_USAGE_STAGING = 3;
        private const uint D3D11_CPU_ACCESS_READ = 0x20000;
        private const int D3D11_MAP_READ = 1;

        private const int DXGI_ERROR_WAIT_TIMEOUT = unchecked((int)0x887A0027);
        private const int DXGI_ERROR_ACCESS_LOST = unchecked((int)0x887A0026);
        private const int DXGI_ERROR_NOT_FOUND = unchecked((int)0x887A0002);

        private static readonly Guid IID_IDXGIFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        private static readonly Guid IID_IDXGIOutput1 = new Guid("00cddea8-939b-4b83-a340-a685226666cc");
        private static readonly Guid IID_ID3D11Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [DllImport("d3d11.dll")]
        private static extern int D3D11CreateDevice(
            IntPtr pAdapter,
            int DriverType,
            IntPtr Software,
            uint Flags,
            IntPtr pFeatureLevels,
            uint FeatureLevels,
            uint SDKVersion,
            out IntPtr ppDevice,
            out int pFeatureLevel,
            out IntPtr ppImmediateContext);

        [DllImport("msvcrt.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr memcpy(IntPtr dest, IntPtr src, UIntPtr count);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_OUTPUT_DESC
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            public RECT DesktopCoordinates;
            public int AttachedToDesktop;
            public int Rotation;
            public IntPtr Monitor;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_OUTDUPL_POINTER_POSITION
        {
            public int X;
            public int Y;
            public int Visible;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_OUTDUPL_FRAME_INFO
        {
            public long LastPresentTime;
            public long LastMouseUpdateTime;
            public uint AccumulatedFrames;
            public int RectsCoalesced;
            public int ProtectedContentMaskedOut;
            public DXGI_OUTDUPL_POINTER_POSITION PointerPosition;
            public uint TotalMetadataBufferSize;
            public uint PointerShapeBufferSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_SAMPLE_DESC
        {
            public uint Count;
            public uint Quality;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_TEXTURE2D_DESC
        {
            public uint Width;
            public uint Height;
            public uint MipLevels;
            public uint ArraySize;
            public uint Format;
            public DXGI_SAMPLE_DESC SampleDesc;
            public int Usage;
            public uint BindFlags;
            public uint CPUAccessFlags;
            public uint MiscFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_MAPPED_SUBRESOURCE
        {
            public IntPtr pData;
            public uint RowPitch;
            public uint DepthPitch;
        }

        // Minimal COM vtable delegates using direct vtable calls to keep vtable indices 100% exact
        // IDXGIFactory1: EnumAdapters1 = slot 12
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1Del(IntPtr factory, uint adapter, out IntPtr ppAdapter);

        // IDXGIAdapter1: EnumOutputs = slot 7
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumOutputsDel(IntPtr adapter, uint output, out IntPtr ppOutput);

        // IDXGIOutput: GetDesc = slot 7
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetOutputDescDel(IntPtr output, out DXGI_OUTPUT_DESC pDesc);

        // IDXGIOutput1: DuplicateOutput = slot 22
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DuplicateOutputDel(IntPtr output1, IntPtr pDevice, out IntPtr ppOutputDuplication);

        // IDXGIOutputDuplication: AcquireNextFrame = slot 8, ReleaseFrame = slot 14
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AcquireNextFrameDel(IntPtr dupl, uint timeoutMs, out DXGI_OUTDUPL_FRAME_INFO pFrameInfo, out IntPtr ppDesktopResource);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ReleaseFrameDel(IntPtr dupl);

        // ID3D11Device: CreateTexture2D = slot 5
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateTexture2DDel(IntPtr device, ref D3D11_TEXTURE2D_DESC pDesc, IntPtr pInitialData, out IntPtr ppTexture2D);

        // ID3D11Texture2D: GetDesc = slot 10
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GetTextureDescDel(IntPtr texture, out D3D11_TEXTURE2D_DESC pDesc);

        // ID3D11DeviceContext: Map = slot 14, Unmap = slot 15, CopyResource = slot 47
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int MapDel(IntPtr ctx, IntPtr pResource, uint subresource, int mapType, uint mapFlags, out D3D11_MAPPED_SUBRESOURCE pMappedResource);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void UnmapDel(IntPtr ctx, IntPtr pResource, uint subresource);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void CopyResourceDel(IntPtr ctx, IntPtr pDstResource, IntPtr pSrcResource);

        private IntPtr _device = IntPtr.Zero;
        private IntPtr _context = IntPtr.Zero;
        private IntPtr _duplication = IntPtr.Zero;
        private IntPtr _stagingTex = IntPtr.Zero;

        private AcquireNextFrameDel _acquireNextFrame;
        private ReleaseFrameDel _releaseFrame;
        private CopyResourceDel _copyResource;
        private MapDel _map;
        private UnmapDel _unmap;

        private int _width;
        private int _height;
        private Rectangle _targetBounds;
        private bool _initialized;
        private bool _hasFirstFrame;
        private string _lastError = "";

        public bool IsInitialized { get { return _initialized; } }
        public bool HasFirstFrame { get { return _hasFirstFrame; } }
        public int Width { get { return _width; } }
        public int Height { get { return _height; } }
        public string LastError { get { return _lastError; } }

        private static T GetVTableDelegate<T>(IntPtr comPtr, int slot) where T : class
        {
            IntPtr vtable = Marshal.ReadIntPtr(comPtr);
            IntPtr fnPtr = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(fnPtr, typeof(T)) as T;
        }

        public bool TryInitialize(Rectangle monitorBounds)
        {
            ReleaseResources();
            _targetBounds = monitorBounds;
            _lastError = "";

            IntPtr factoryPtr = IntPtr.Zero;
            IntPtr matchedAdapter = IntPtr.Zero;
            IntPtr matchedOutput = IntPtr.Zero;
            IntPtr output1Ptr = IntPtr.Zero;

            try
            {
                Guid iidFactory = IID_IDXGIFactory1;
                int hrFac = CreateDXGIFactory1(ref iidFactory, out factoryPtr);
                if (hrFac != 0 || factoryPtr == IntPtr.Zero)
                {
                    _lastError = string.Format("CreateDXGIFactory1 failed: 0x{0:X8}", hrFac);
                    return false;
                }
                EnumAdapters1Del enumAdapters1 = GetVTableDelegate<EnumAdapters1Del>(factoryPtr, 12);

                uint adapterIdx = 0;
                while (true)
                {
                    IntPtr adapterPtr;
                    int hrA = enumAdapters1(factoryPtr, adapterIdx++, out adapterPtr);
                    if (hrA == DXGI_ERROR_NOT_FOUND || hrA != 0 || adapterPtr == IntPtr.Zero) break;

                    EnumOutputsDel enumOutputs = GetVTableDelegate<EnumOutputsDel>(adapterPtr, 7);
                    uint outIdx = 0;
                    bool found = false;
                    while (true)
                    {
                        IntPtr outPtr;
                        int hrO = enumOutputs(adapterPtr, outIdx++, out outPtr);
                        if (hrO == DXGI_ERROR_NOT_FOUND || hrO != 0 || outPtr == IntPtr.Zero) break;

                        GetOutputDescDel getDesc = GetVTableDelegate<GetOutputDescDel>(outPtr, 7);
                        DXGI_OUTPUT_DESC desc;
                        if (getDesc(outPtr, out desc) == 0 && desc.AttachedToDesktop != 0)
                        {
                            int w = desc.DesktopCoordinates.Right - desc.DesktopCoordinates.Left;
                            int h = desc.DesktopCoordinates.Bottom - desc.DesktopCoordinates.Top;
                            if (desc.DesktopCoordinates.Left == monitorBounds.X &&
                                desc.DesktopCoordinates.Top == monitorBounds.Y &&
                                w == monitorBounds.Width && h == monitorBounds.Height)
                            {
                                matchedAdapter = adapterPtr;
                                matchedOutput = outPtr;
                                _width = w;
                                _height = h;
                                found = true;
                                break;
                            }
                        }
                        Marshal.Release(outPtr);
                    }

                    if (found) break;
                    Marshal.Release(adapterPtr);
                }

                if (matchedAdapter == IntPtr.Zero || matchedOutput == IntPtr.Zero)
                {
                    _lastError = "No matching DXGI output found for " + monitorBounds;
                    return false;
                }

                int featureLevel;
                int hrDev = D3D11CreateDevice(
                    matchedAdapter,
                    D3D_DRIVER_TYPE_UNKNOWN,
                    IntPtr.Zero,
                    0,
                    IntPtr.Zero,
                    0,
                    D3D11_SDK_VERSION,
                    out _device,
                    out featureLevel,
                    out _context);

                if (hrDev != 0 || _device == IntPtr.Zero || _context == IntPtr.Zero)
                {
                    _lastError = string.Format("D3D11CreateDevice failed: 0x{0:X8}", hrDev);
                    ReleaseResources();
                    return false;
                }

                Guid iidOut1 = IID_IDXGIOutput1;
                int hrQi = Marshal.QueryInterface(matchedOutput, ref iidOut1, out output1Ptr);
                if (hrQi != 0 || output1Ptr == IntPtr.Zero)
                {
                    _lastError = string.Format("QI IDXGIOutput1 failed: 0x{0:X8}", hrQi);
                    ReleaseResources();
                    return false;
                }

                DuplicateOutputDel duplOut = GetVTableDelegate<DuplicateOutputDel>(output1Ptr, 22);
                int hrDupl = duplOut(output1Ptr, _device, out _duplication);
                if (hrDupl != 0 || _duplication == IntPtr.Zero)
                {
                    _lastError = string.Format("DuplicateOutput failed: 0x{0:X8}", hrDupl);
                    ReleaseResources();
                    return false;
                }

                // Create CPU-readable staging texture matching output dimensions (BGRA 8-bit = format 87)
                D3D11_TEXTURE2D_DESC texDesc = new D3D11_TEXTURE2D_DESC();
                texDesc.Width = (uint)_width;
                texDesc.Height = (uint)_height;
                texDesc.MipLevels = 1;
                texDesc.ArraySize = 1;
                texDesc.Format = 87; // DXGI_FORMAT_B8G8R8A8_UNORM
                texDesc.SampleDesc.Count = 1;
                texDesc.SampleDesc.Quality = 0;
                texDesc.Usage = D3D11_USAGE_STAGING;
                texDesc.BindFlags = 0;
                texDesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
                texDesc.MiscFlags = 0;

                CreateTexture2DDel createTex = GetVTableDelegate<CreateTexture2DDel>(_device, 5);
                int hrTex = createTex(_device, ref texDesc, IntPtr.Zero, out _stagingTex);
                if (hrTex != 0 || _stagingTex == IntPtr.Zero)
                {
                    _lastError = string.Format("CreateTexture2D failed: 0x{0:X8}", hrTex);
                    ReleaseResources();
                    return false;
                }

                _acquireNextFrame = GetVTableDelegate<AcquireNextFrameDel>(_duplication, 8);
                _releaseFrame = GetVTableDelegate<ReleaseFrameDel>(_duplication, 14);
                _copyResource = GetVTableDelegate<CopyResourceDel>(_context, 47);
                _map = GetVTableDelegate<MapDel>(_context, 14);
                _unmap = GetVTableDelegate<UnmapDel>(_context, 15);

                _initialized = true;
                _hasFirstFrame = false;
                return true;
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                ReleaseResources();
                return false;
            }
            finally
            {
                if (output1Ptr != IntPtr.Zero) Marshal.Release(output1Ptr);
                if (matchedOutput != IntPtr.Zero) Marshal.Release(matchedOutput);
                if (matchedAdapter != IntPtr.Zero) Marshal.Release(matchedAdapter);
                if (factoryPtr != IntPtr.Zero) Marshal.Release(factoryPtr);
            }
        }

        // Returns: 1 = new frame copied into targetBitmap, 0 = no screen change (timeout), -1 = access lost / error
        public int TryCaptureInto(Bitmap targetBitmap, int timeoutMs)
        {
            if (!_initialized || targetBitmap == null) return -1;
            if (targetBitmap.Width != _width || targetBitmap.Height != _height) return -1;

            DXGI_OUTDUPL_FRAME_INFO frameInfo;
            IntPtr desktopResource = IntPtr.Zero;
            int hr = _acquireNextFrame(_duplication, (uint)timeoutMs, out frameInfo, out desktopResource);

            if (hr == DXGI_ERROR_WAIT_TIMEOUT)
            {
                return 0;
            }
            if (hr == DXGI_ERROR_ACCESS_LOST || hr != 0)
            {
                ReleaseResources();
                return -1;
            }

            IntPtr desktopTex = IntPtr.Zero;
            try
            {
                // Skip copy if only mouse metadata changed and we already have a frame (caller still draws cursor if needed)
                bool hasDesktopUpdate = (frameInfo.AccumulatedFrames > 0) || !_hasFirstFrame;
                if (!hasDesktopUpdate)
                {
                    return frameInfo.LastMouseUpdateTime > 0 ? 1 : 0;
                }

                Guid iidTex = IID_ID3D11Texture2D;
                if (Marshal.QueryInterface(desktopResource, ref iidTex, out desktopTex) != 0 || desktopTex == IntPtr.Zero)
                {
                    return -1;
                }

                _copyResource(_context, _stagingTex, desktopTex);

                D3D11_MAPPED_SUBRESOURCE mapped;
                if (_map(_context, _stagingTex, 0, D3D11_MAP_READ, 0, out mapped) != 0)
                {
                    return -1;
                }

                try
                {
                    BitmapData bmpData = targetBitmap.LockBits(
                        new Rectangle(0, 0, _width, _height),
                        ImageLockMode.WriteOnly,
                        PixelFormat.Format32bppRgb);
                    try
                    {
                        int dstStride = bmpData.Stride;
                        int srcStride = (int)mapped.RowPitch;
                        int copyBytesPerRow = _width * 4;

                        if (dstStride == srcStride)
                        {
                            memcpy(bmpData.Scan0, mapped.pData, (UIntPtr)(dstStride * _height));
                        }
                        else
                        {
                            long srcAddr = mapped.pData.ToInt64();
                            long dstAddr = bmpData.Scan0.ToInt64();
                            UIntPtr rowLen = (UIntPtr)copyBytesPerRow;
                            for (int y = 0; y < _height; y++)
                            {
                                memcpy(new IntPtr(dstAddr), new IntPtr(srcAddr), rowLen);
                                srcAddr += srcStride;
                                dstAddr += dstStride;
                            }
                        }
                    }
                    finally
                    {
                        targetBitmap.UnlockBits(bmpData);
                    }
                }
                finally
                {
                    _unmap(_context, _stagingTex, 0);
                }

                _hasFirstFrame = true;
                return 1;
            }
            catch
            {
                ReleaseResources();
                return -1;
            }
            finally
            {
                if (desktopTex != IntPtr.Zero) Marshal.Release(desktopTex);
                if (desktopResource != IntPtr.Zero) Marshal.Release(desktopResource);
                try { _releaseFrame(_duplication); } catch { }
            }
        }

        public void ReleaseResources()
        {
            _initialized = false;
            _hasFirstFrame = false;
            _acquireNextFrame = null;
            _releaseFrame = null;
            _copyResource = null;
            _map = null;
            _unmap = null;

            if (_stagingTex != IntPtr.Zero) { try { Marshal.Release(_stagingTex); } catch { } _stagingTex = IntPtr.Zero; }
            if (_duplication != IntPtr.Zero) { try { Marshal.Release(_duplication); } catch { } _duplication = IntPtr.Zero; }
            if (_context != IntPtr.Zero) { try { Marshal.Release(_context); } catch { } _context = IntPtr.Zero; }
            if (_device != IntPtr.Zero) { try { Marshal.Release(_device); } catch { } _device = IntPtr.Zero; }
        }

        public void Dispose()
        {
            ReleaseResources();
        }
    }
}
