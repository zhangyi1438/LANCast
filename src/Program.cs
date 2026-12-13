using System;
using System.Threading;
using System.Windows.Forms;
using LanCast.Core;
using LanCast.Models;
using LanCast.Native;
using LanCast.Network;
using LanCast.UI;

namespace LanCast
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // Must be called before any WinForms/GDI screen calls for accurate HiDPI multi-monitor capture
            Win32Native.EnableDpiAwareness();

            // Optional headless CLI host mode for unattended startup or automated testing:
            // LanCast.exe --host --port 19527 --password 123456 --no-approval
            if (HasArg(args, "--host"))
            {
                RunHeadlessHost(args);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                MessageBox.Show("运行异常:\r\n" + e.Exception.Message, "LanCast", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            Application.Run(new MainForm());
        }

        private static void RunHeadlessHost(string[] args)
        {
            HostConfig cfg = new HostConfig();
            string portStr = GetArgValue(args, "--port");
            int port;
            if (!string.IsNullOrEmpty(portStr) && int.TryParse(portStr, out port))
            {
                cfg.Port = port;
            }
            string pwd = GetArgValue(args, "--password");
            if (pwd != null)
            {
                cfg.Password = pwd;
                cfg.RequirePassword = !string.IsNullOrEmpty(pwd);
            }
            if (HasArg(args, "--no-approval"))
            {
                cfg.RequireApproval = false;
            }
            if (HasArg(args, "--view-only"))
            {
                cfg.AllowRemoteControl = false;
            }

            using (LanCastServer server = new LanCastServer(cfg))
            using (LanDiscoveryService discovery = new LanDiscoveryService())
            {
                server.Start();
                discovery.StartListener();
                discovery.SetHostBroadcasting(true, delegate
                {
                    var mons = ScreenCaptureService.GetMonitors();
                    return new DiscoveredDevice
                    {
                        machineName = Environment.MachineName,
                        port = cfg.Port,
                        screenWidth = mons.Count > 0 ? mons[0].width : 1920,
                        screenHeight = mons.Count > 0 ? mons[0].height : 1080,
                        monitorCount = mons.Count,
                        requirePassword = cfg.RequirePassword,
                        requireApproval = cfg.RequireApproval,
                        audioEnabled = cfg.EnableAudio
                    };
                });

                ManualResetEvent quit = new ManualResetEvent(false);
                Console.CancelKeyPress += delegate(object s, ConsoleCancelEventArgs e)
                {
                    e.Cancel = true;
                    quit.Set();
                };
                quit.WaitOne();
            }
        }

        private static bool HasArg(string[] args, string flag)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string GetArgValue(string[] args, string flag)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }
    }
}
