using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using LanCast.Native;

namespace LanCast.Core
{
    public class InputInjector
    {
        private readonly object _keyLock = new object();
        private readonly HashSet<ushort> _pressedKeys = new HashSet<ushort>();

        public void HandleMouse(string action, double nx, double ny, string button, int delta, int monitorIndex)
        {
            if (nx < 0.0) nx = 0.0;
            if (nx > 1.0) nx = 1.0;
            if (ny < 0.0) ny = 0.0;
            if (ny > 1.0) ny = 1.0;

            int actualIndex;
            Rectangle mon = ScreenCaptureService.GetMonitorBounds(monitorIndex, out actualIndex);

            int vLeft = Win32Native.GetSystemMetrics(Win32Native.SM_XVIRTUALSCREEN);
            int vTop = Win32Native.GetSystemMetrics(Win32Native.SM_YVIRTUALSCREEN);
            int vWidth = Math.Max(1, Win32Native.GetSystemMetrics(Win32Native.SM_CXVIRTUALSCREEN));
            int vHeight = Math.Max(1, Win32Native.GetSystemMetrics(Win32Native.SM_CYVIRTUALSCREEN));

            double px = mon.X + nx * Math.Max(1, mon.Width - 1);
            double py = mon.Y + ny * Math.Max(1, mon.Height - 1);

            int absX = (int)Math.Round(((px - vLeft) * 65535.0) / Math.Max(1, vWidth - 1));
            int absY = (int)Math.Round(((py - vTop) * 65535.0) / Math.Max(1, vHeight - 1));

            if (absX < 0) absX = 0;
            if (absX > 65535) absX = 65535;
            if (absY < 0) absY = 0;
            if (absY > 65535) absY = 65535;

            uint moveFlags = Win32Native.MOUSEEVENTF_MOVE | Win32Native.MOUSEEVENTF_ABSOLUTE | Win32Native.MOUSEEVENTF_VIRTUALDESK;

            if (action == "move")
            {
                SendMouseInput(absX, absY, 0, moveFlags);
            }
            else if (action == "down")
            {
                uint btnFlag = GetMouseButtonFlag(button, true);
                if (btnFlag != 0)
                {
                    SendMouseInput(absX, absY, 0, moveFlags | btnFlag);
                }
            }
            else if (action == "up")
            {
                uint btnFlag = GetMouseButtonFlag(button, false);
                if (btnFlag != 0)
                {
                    SendMouseInput(absX, absY, 0, moveFlags | btnFlag);
                }
            }
            else if (action == "dblclick")
            {
                uint down = Win32Native.MOUSEEVENTF_LEFTDOWN;
                uint up = Win32Native.MOUSEEVENTF_LEFTUP;
                SendMouseInput(absX, absY, 0, moveFlags | down);
                SendMouseInput(absX, absY, 0, moveFlags | up);
                SendMouseInput(absX, absY, 0, moveFlags | down);
                SendMouseInput(absX, absY, 0, moveFlags | up);
            }
            else if (action == "wheel")
            {
                SendMouseInput(absX, absY, (uint)delta, moveFlags | Win32Native.MOUSEEVENTF_WHEEL);
            }
            else if (action == "hwheel")
            {
                SendMouseInput(absX, absY, (uint)delta, moveFlags | Win32Native.MOUSEEVENTF_HWHEEL);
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
            Win32Native.SendInput(1, inputs, Marshal.SizeOf(typeof(Win32Native.INPUT)));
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
                Win32Native.SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(Win32Native.INPUT)));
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

        private static void SendMouseInput(int dx, int dy, uint mouseData, uint flags)
        {
            Win32Native.INPUT[] inputs = new Win32Native.INPUT[1];
            inputs[0].type = Win32Native.INPUT_MOUSE;
            inputs[0].U.mi.dx = dx;
            inputs[0].U.mi.dy = dy;
            inputs[0].U.mi.mouseData = mouseData;
            inputs[0].U.mi.dwFlags = flags;
            Win32Native.SendInput(1, inputs, Marshal.SizeOf(typeof(Win32Native.INPUT)));
        }

        private static bool IsExtendedKey(ushort vk)
        {
            return vk == 0x21 || // PageUp
                   vk == 0x22 || // PageDown
                   vk == 0x23 || // End
                   vk == 0x24 || // Home
                   vk == 0x25 || // Left
                   vk == 0x26 || // Up
                   vk == 0x27 || // Right
                   vk == 0x28 || // Down
                   vk == 0x2C || // PrintScreen
                   vk == 0x2D || // Insert
                   vk == 0x2E || // Delete
                   vk == 0x5B || // LWin
                   vk == 0x5C || // RWin
                   vk == 0x5D || // Apps
                   vk == 0x6F || // Numpad Divide
                   vk == 0x90 || // NumLock
                   vk == 0xA3 || // RControl
                   vk == 0xA5;   // RMenu (AltGr)
        }
    }
}
