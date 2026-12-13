using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using LanCast.Native;
using LanCast.Network;

namespace LanCast.Core
{
    public class InputInjector
    {
        private readonly object _keyLock = new object();
        private readonly HashSet<ushort> _pressedKeys = new HashSet<ushort>();
        private readonly int _inputStructSize = Marshal.SizeOf(typeof(Win32Native.INPUT));
        private readonly Win32Native.INPUT[] _singleInput = new Win32Native.INPUT[1];
        private readonly object _mouseLock = new object();

        // Cached monitor layout & virtual desktop bounds to avoid 5+ Win32 syscalls per mouse move
        private readonly Stopwatch _cacheClock = Stopwatch.StartNew();
        private long _lastMetricsRefreshMs = -99999;
        private Rectangle[] _cachedScreens = new Rectangle[0];
        private int _vLeft;
        private int _vTop;
        private int _vWidth = 1920;
        private int _vHeight = 1080;

        public void InvalidateMonitorCache()
        {
            _lastMetricsRefreshMs = -99999;
        }

        private void EnsureMetricsFresh()
        {
            long now = _cacheClock.ElapsedMilliseconds;
            if (now - _lastMetricsRefreshMs < 2000 && _cachedScreens.Length > 0)
            {
                return;
            }
            Screen[] screens = Screen.AllScreens;
            Rectangle[] rects = new Rectangle[screens.Length];
            for (int i = 0; i < screens.Length; i++)
            {
                rects[i] = screens[i].Bounds;
            }
            _cachedScreens = rects;
            _vLeft = Win32Native.GetSystemMetrics(Win32Native.SM_XVIRTUALSCREEN);
            _vTop = Win32Native.GetSystemMetrics(Win32Native.SM_YVIRTUALSCREEN);
            _vWidth = Math.Max(1, Win32Native.GetSystemMetrics(Win32Native.SM_CXVIRTUALSCREEN));
            _vHeight = Math.Max(1, Win32Native.GetSystemMetrics(Win32Native.SM_CYVIRTUALSCREEN));
            _lastMetricsRefreshMs = now;
        }

        private void MapNormalizedToVirtualDesktop(double nx, double ny, int monitorIndex, out int absX, out int absY)
        {
            EnsureMetricsFresh();

            if (nx < 0.0) nx = 0.0;
            else if (nx > 1.0) nx = 1.0;
            if (ny < 0.0) ny = 0.0;
            else if (ny > 1.0) ny = 1.0;

            Rectangle mon;
            if (_cachedScreens.Length == 0)
            {
                mon = new Rectangle(0, 0, 1920, 1080);
            }
            else
            {
                int idx = (monitorIndex >= 0 && monitorIndex < _cachedScreens.Length) ? monitorIndex : 0;
                mon = _cachedScreens[idx];
            }

            double px = mon.X + nx * Math.Max(1, mon.Width - 1);
            double py = mon.Y + ny * Math.Max(1, mon.Height - 1);

            absX = (int)Math.Round(((px - _vLeft) * 65535.0) / Math.Max(1, _vWidth - 1));
            absY = (int)Math.Round(((py - _vTop) * 65535.0) / Math.Max(1, _vHeight - 1));

            if (absX < 0) absX = 0;
            else if (absX > 65535) absX = 65535;
            if (absY < 0) absY = 0;
            else if (absY > 65535) absY = 65535;
        }

        // Ultra-fast zero-allocation path for 5-byte binary mouse move packets
        public void HandleMouseMoveFast(ushort normX, ushort normY, int monitorIndex)
        {
            int absX, absY;
            MapNormalizedToVirtualDesktop(normX / 65535.0, normY / 65535.0, monitorIndex, out absX, out absY);
            SendMouseInputFast(absX, absY, 0,
                Win32Native.MOUSEEVENTF_MOVE | Win32Native.MOUSEEVENTF_ABSOLUTE | Win32Native.MOUSEEVENTF_VIRTUALDESK);
        }

        // Ultra-fast zero-allocation path for 9-byte binary mouse down/up/wheel packets
        public void HandleMouseEventFast(byte actionCode, byte buttonCode, ushort normX, ushort normY, short delta, int monitorIndex)
        {
            int absX, absY;
            MapNormalizedToVirtualDesktop(normX / 65535.0, normY / 65535.0, monitorIndex, out absX, out absY);
            uint moveFlags = Win32Native.MOUSEEVENTF_MOVE | Win32Native.MOUSEEVENTF_ABSOLUTE | Win32Native.MOUSEEVENTF_VIRTUALDESK;

            if (actionCode == WebSocketProtocol.MouseActionDown)
            {
                uint btnFlag = GetMouseButtonFlagByCode(buttonCode, true);
                SendMouseInputFast(absX, absY, 0, moveFlags | btnFlag);
            }
            else if (actionCode == WebSocketProtocol.MouseActionUp)
            {
                uint btnFlag = GetMouseButtonFlagByCode(buttonCode, false);
                SendMouseInputFast(absX, absY, 0, moveFlags | btnFlag);
            }
            else if (actionCode == WebSocketProtocol.MouseActionWheel)
            {
                SendMouseInputFast(absX, absY, (uint)(int)delta, moveFlags | Win32Native.MOUSEEVENTF_WHEEL);
            }
            else if (actionCode == WebSocketProtocol.MouseActionHWheel)
            {
                SendMouseInputFast(absX, absY, (uint)(int)delta, moveFlags | Win32Native.MOUSEEVENTF_HWHEEL);
            }
        }

        public void HandleMouse(string action, double nx, double ny, string button, int delta, int monitorIndex)
        {
            int absX, absY;
            MapNormalizedToVirtualDesktop(nx, ny, monitorIndex, out absX, out absY);

            uint moveFlags = Win32Native.MOUSEEVENTF_MOVE | Win32Native.MOUSEEVENTF_ABSOLUTE | Win32Native.MOUSEEVENTF_VIRTUALDESK;

            if (action == "move")
            {
                SendMouseInputFast(absX, absY, 0, moveFlags);
            }
            else if (action == "down")
            {
                uint btnFlag = GetMouseButtonFlag(button, true);
                if (btnFlag != 0)
                {
                    SendMouseInputFast(absX, absY, 0, moveFlags | btnFlag);
                }
            }
            else if (action == "up")
            {
                uint btnFlag = GetMouseButtonFlag(button, false);
                if (btnFlag != 0)
                {
                    SendMouseInputFast(absX, absY, 0, moveFlags | btnFlag);
                }
            }
            else if (action == "dblclick")
            {
                uint down = Win32Native.MOUSEEVENTF_LEFTDOWN;
                uint up = Win32Native.MOUSEEVENTF_LEFTUP;
                SendMouseInputFast(absX, absY, 0, moveFlags | down);
                SendMouseInputFast(absX, absY, 0, moveFlags | up);
                SendMouseInputFast(absX, absY, 0, moveFlags | down);
                SendMouseInputFast(absX, absY, 0, moveFlags | up);
            }
            else if (action == "wheel")
            {
                SendMouseInputFast(absX, absY, (uint)delta, moveFlags | Win32Native.MOUSEEVENTF_WHEEL);
            }
            else if (action == "hwheel")
            {
                SendMouseInputFast(absX, absY, (uint)delta, moveFlags | Win32Native.MOUSEEVENTF_HWHEEL);
            }
        }

        public void HandleKey(int vkCode, bool isDown)
        {
            if (vkCode <= 0 || vkCode > 255)
            {
                return;
            }
            ushort vk = (ushort)vkCode;
            ushort scan = (ushort)Win32Native.MapVirtualKey(vk, Win32Native.MAPVK_VK_TO_VSC);
            uint flags = 0;
            if (IsExtendedKey(vk))
            {
                flags |= Win32Native.KEYEVENTF_EXTENDEDKEY;
            }
            if (!isDown)
            {
                flags |= Win32Native.KEYEVENTF_KEYUP;
            }

            lock (_keyLock)
            {
                if (isDown) _pressedKeys.Add(vk);
                else _pressedKeys.Remove(vk);
            }

            Win32Native.INPUT[] inputs = new Win32Native.INPUT[1];
            inputs[0].type = Win32Native.INPUT_KEYBOARD;
            inputs[0].U.ki.wVk = vk;
            inputs[0].U.ki.wScan = scan;
            inputs[0].U.ki.dwFlags = flags;
            Win32Native.SendInput(1, inputs, _inputStructSize);
        }

        public void InjectUnicodeText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            List<Win32Native.INPUT> list = new List<Win32Native.INPUT>(text.Length * 2);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\r') continue;
                if (ch == '\n')
                {
                    HandleKey(0x0D, true);
                    HandleKey(0x0D, false);
                    continue;
                }

                Win32Native.INPUT down = new Win32Native.INPUT();
                down.type = Win32Native.INPUT_KEYBOARD;
                down.U.ki.wVk = 0;
                down.U.ki.wScan = ch;
                down.U.ki.dwFlags = Win32Native.KEYEVENTF_UNICODE;
                list.Add(down);

                Win32Native.INPUT up = new Win32Native.INPUT();
                up.type = Win32Native.INPUT_KEYBOARD;
                up.U.ki.wVk = 0;
                up.U.ki.wScan = ch;
                up.U.ki.dwFlags = Win32Native.KEYEVENTF_UNICODE | Win32Native.KEYEVENTF_KEYUP;
                list.Add(up);
            }

            if (list.Count > 0)
            {
                Win32Native.INPUT[] arr = list.ToArray();
                Win32Native.SendInput((uint)arr.Length, arr, _inputStructSize);
            }
        }

        public void TriggerShortcut(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            switch (name)
            {
                case "win":
                    TapCombo(new ushort[] { 0x5B });
                    break;
                case "win_d":
                    TapCombo(new ushort[] { 0x5B, 0x44 });
                    break;
                case "win_e":
                    TapCombo(new ushort[] { 0x5B, 0x45 });
                    break;
                case "alt_tab":
                    TapCombo(new ushort[] { 0x12, 0x09 });
                    break;
                case "alt_f4":
                    TapCombo(new ushort[] { 0x12, 0x73 });
                    break;
                case "ctrl_shift_esc":
                    TapCombo(new ushort[] { 0x11, 0x10, 0x1B });
                    break;
                case "ctrl_c":
                    TapCombo(new ushort[] { 0x11, 0x43 });
                    break;
                case "ctrl_v":
                    TapCombo(new ushort[] { 0x11, 0x56 });
                    break;
                case "ctrl_a":
                    TapCombo(new ushort[] { 0x11, 0x41 });
                    break;
                case "print_screen":
                    TapCombo(new ushort[] { 0x2C });
                    break;
                case "lock":
                    Win32Native.LockWorkStation();
                    break;
            }
        }

        public void ReleaseAllKeys()
        {
            ushort[] keys;
            lock (_keyLock)
            {
                keys = new ushort[_pressedKeys.Count];
                _pressedKeys.CopyTo(keys);
                _pressedKeys.Clear();
            }
            for (int i = 0; i < keys.Length; i++)
            {
                HandleKey(keys[i], false);
            }
        }

        private void TapCombo(ushort[] vks)
        {
            for (int i = 0; i < vks.Length; i++)
            {
                HandleKey(vks[i], true);
            }
            for (int i = vks.Length - 1; i >= 0; i--)
            {
                HandleKey(vks[i], false);
            }
        }

        private static uint GetMouseButtonFlagByCode(byte code, bool isDown)
        {
            if (code == WebSocketProtocol.MouseButtonRight)
            {
                return isDown ? Win32Native.MOUSEEVENTF_RIGHTDOWN : Win32Native.MOUSEEVENTF_RIGHTUP;
            }
            if (code == WebSocketProtocol.MouseButtonMiddle)
            {
                return isDown ? Win32Native.MOUSEEVENTF_MIDDLEDOWN : Win32Native.MOUSEEVENTF_MIDDLEUP;
            }
            return isDown ? Win32Native.MOUSEEVENTF_LEFTDOWN : Win32Native.MOUSEEVENTF_LEFTUP;
        }

        private static uint GetMouseButtonFlag(string button, bool isDown)
        {
            if (button == "right")
            {
                return isDown ? Win32Native.MOUSEEVENTF_RIGHTDOWN : Win32Native.MOUSEEVENTF_RIGHTUP;
            }
            if (button == "middle")
            {
                return isDown ? Win32Native.MOUSEEVENTF_MIDDLEDOWN : Win32Native.MOUSEEVENTF_MIDDLEUP;
            }
            return isDown ? Win32Native.MOUSEEVENTF_LEFTDOWN : Win32Native.MOUSEEVENTF_LEFTUP;
        }

        private void SendMouseInputFast(int dx, int dy, uint mouseData, uint flags)
        {
            lock (_mouseLock)
            {
                _singleInput[0].type = Win32Native.INPUT_MOUSE;
                _singleInput[0].U.mi.dx = dx;
                _singleInput[0].U.mi.dy = dy;
                _singleInput[0].U.mi.mouseData = mouseData;
                _singleInput[0].U.mi.dwFlags = flags;
                _singleInput[0].U.mi.time = 0;
                _singleInput[0].U.mi.dwExtraInfo = UIntPtr.Zero;
                Win32Native.SendInput(1, _singleInput, _inputStructSize);
            }
        }

        private static bool IsExtendedKey(ushort vk)
        {
            return vk == 0x21 || vk == 0x22 || vk == 0x23 || vk == 0x24 ||
                   vk == 0x25 || vk == 0x26 || vk == 0x27 || vk == 0x28 ||
                   vk == 0x2C || vk == 0x2D || vk == 0x2E || vk == 0x5B ||
                   vk == 0x5C || vk == 0x5D || vk == 0x6F || vk == 0x90 ||
                   vk == 0xA3 || vk == 0xA5;
        }
    }
}
