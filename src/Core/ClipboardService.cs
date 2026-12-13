using System;
using System.Threading;
using System.Windows.Forms;
using LanCast.Native;

namespace LanCast.Core
{
    public class ClipboardService : IDisposable
    {
        public event Action<string> ClipboardTextChanged;

        private Thread _pollThread;
        private volatile bool _running;
        private volatile bool _disposed;
        private uint _lastSeq;
        private string _lastText = "";
        private readonly object _lock = new object();

        public void Start()
        {
            if (_running || _disposed) return;
            _running = true;
            _lastSeq = Win32Native.GetClipboardSequenceNumber();
            _pollThread = new Thread(PollLoop);
            _pollThread.IsBackground = true;
            _pollThread.Name = "LanCast-Clipboard";
            _pollThread.Start();
        }

        public void Stop()
        {
            _running = false;
            Thread t = _pollThread;
            _pollThread = null;
            if (t != null && t.IsAlive)
            {
                try { t.Join(500); } catch { }
            }
        }

        public string GetTextSafe()
        {
            string result = "";
            ManualResetEvent done = new ManualResetEvent(false);
            Thread sta = new Thread(delegate()
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        result = Clipboard.GetText() ?? "";
                    }
                }
                catch { }
                finally
                {
                    done.Set();
                }
            });
            sta.SetApartmentState(ApartmentState.STA);
            sta.IsBackground = true;
            sta.Start();
            done.WaitOne(1000);
            return result;
        }

        public void SetTextSafe(string text)
        {
            if (text == null) text = "";
            lock (_lock)
            {
                _lastText = text;
            }
            ManualResetEvent done = new ManualResetEvent(false);
            Thread sta = new Thread(delegate()
            {
                try
                {
                    if (text.Length == 0)
                    {
                        Clipboard.Clear();
                    }
                    else
                    {
                        Clipboard.SetText(text);
                    }
                }
                catch { }
                finally
                {
                    lock (_lock)
                    {
                        _lastSeq = Win32Native.GetClipboardSequenceNumber();
                    }
                    done.Set();
                }
            });
            sta.SetApartmentState(ApartmentState.STA);
            sta.IsBackground = true;
            sta.Start();
            done.WaitOne(1000);
        }

        private void PollLoop()
        {
            while (_running)
            {
                try
                {
                    uint seq = Win32Native.GetClipboardSequenceNumber();
                    bool seqChanged;
                    lock (_lock)
                    {
                        seqChanged = (seq != _lastSeq);
                        if (seqChanged) _lastSeq = seq;
                    }

                    if (seqChanged)
                    {
                        string text = GetTextSafe();
                        bool shouldRaise = false;
                        lock (_lock)
                        {
                            if (!string.IsNullOrEmpty(text) && text != _lastText)
                            {
                                _lastText = text;
                                shouldRaise = true;
                            }
                        }

                        if (shouldRaise)
                        {
                            // Limit clipboard broadcast size to 256 KB
                            if (text.Length > 262144)
                            {
                                text = text.Substring(0, 262144);
                            }
                            Action<string> h = ClipboardTextChanged;
                            if (h != null) h(text);
                        }
                    }
                }
                catch { }

                Thread.Sleep(450);
            }
        }

        public void Dispose()
        {
            _disposed = true;
            Stop();
        }
    }
}
