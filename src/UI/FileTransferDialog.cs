using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using LanCast.Models;
using LanCast.Network;

namespace LanCast.UI
{
    public class FileTransferDialog : Form
    {
        private readonly LanCastClient _client;
        private readonly ListView _listView;
        private readonly ProgressBar _progressBar;
        private readonly Label _statusLabel;
        private readonly Button _btnUpload;
        private readonly Button _btnDownload;
        private readonly Button _btnDelete;
        private readonly Button _btnRefresh;

        public FileTransferDialog(LanCastClient client)
        {
            _client = client;

            Text = "LanCast - 局域网文件传输（支持拖拽上传）";
            Size = new Size(640, 460);
            MinimumSize = new Size(560, 380);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.BgDark;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontNormal;
            AllowDrop = true;
            Icon = Theme.CreateAppIcon();

            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 52;
            topBar.BackColor = Theme.PanelBg;
            topBar.Padding = new Padding(12, 8, 12, 8);
            Controls.Add(topBar);

            _btnUpload = Theme.CreateButton("上传文件...", Theme.Accent, 110, 34);
            _btnUpload.Location = new Point(12, 9);
            _btnUpload.Click += OnUploadClick;

            _btnDownload = Theme.CreateButton("下载选中", Theme.Green, 100, 34);
            _btnDownload.Location = new Point(132, 9);
            _btnDownload.Click += OnDownloadClick;

            _btnDelete = Theme.CreateButton("删除选中", Theme.Red, 96, 34);
            _btnDelete.Location = new Point(242, 9);
            _btnDelete.Click += OnDeleteClick;

            _btnRefresh = Theme.CreateButton("刷新列表", Theme.PanelAlt, 96, 34);
            _btnRefresh.Location = new Point(348, 9);
            _btnRefresh.Click += delegate { RefreshFilesAsync(); };

            Label hint = Theme.CreateLabel("提示: 可直接拖入本地文件上传", Theme.TextMuted, Theme.FontNormal);
            hint.Location = new Point(456, 17);

            topBar.Controls.Add(_btnUpload);
            topBar.Controls.Add(_btnDownload);
            topBar.Controls.Add(_btnDelete);
            topBar.Controls.Add(_btnRefresh);
            topBar.Controls.Add(hint);

            Panel bottomBar = new Panel();
            bottomBar.Dock = DockStyle.Bottom;
            bottomBar.Height = 52;
            bottomBar.BackColor = Theme.PanelBg;
            bottomBar.Padding = new Padding(12, 6, 12, 6);
            Controls.Add(bottomBar);

            _statusLabel = Theme.CreateLabel("就绪", Theme.TextMuted, Theme.FontNormal);
            _statusLabel.Location = new Point(12, 6);
            bottomBar.Controls.Add(_statusLabel);

            _progressBar = new ProgressBar();
            _progressBar.Location = new Point(12, 28);
            _progressBar.Size = new Size(595, 14);
            _progressBar.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            bottomBar.Controls.Add(_progressBar);

            _listView = new ListView();
            _listView.Dock = DockStyle.Fill;
            _listView.View = View.Details;
            _listView.FullRowSelect = true;
            _listView.MultiSelect = false;
            _listView.BackColor = Theme.InputBg;
            _listView.ForeColor = Theme.TextPrimary;
            _listView.BorderStyle = BorderStyle.None;
            _listView.Columns.Add("文件名", 320);
            _listView.Columns.Add("大小", 110);
            _listView.Columns.Add("修改时间", 160);
            _listView.DoubleClick += OnDownloadClick;
            Controls.Add(_listView);
            _listView.BringToFront();

            DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effect = DragDropEffects.Copy;
                }
            };
            DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0)
                {
                    UploadFilesAsync(files);
                }
            };

            Shown += delegate { RefreshFilesAsync(); };
        }

        public void RefreshFilesAsync()
        {
            SetStatus("正在加载远程共享目录...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    List<SharedFileItem> files = _client.ListRemoteFiles();
                    SafeUi(delegate
                    {
                        _listView.BeginUpdate();
                        _listView.Items.Clear();
                        for (int i = 0; i < files.Count; i++)
                        {
                            SharedFileItem f = files[i];
                            ListViewItem item = new ListViewItem(f.name);
                            item.SubItems.Add(FormatSize(f.size));
                            item.SubItems.Add(f.modified);
                            item.Tag = f;
                            _listView.Items.Add(item);
                        }
                        _listView.EndUpdate();
                        _statusLabel.Text = string.Format("共 {0} 个共享文件", files.Count);
                    });
                }
                catch (Exception ex)
                {
                    SetStatus("刷新失败: " + ex.Message);
                }
            });
        }

        private void OnUploadClick(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Multiselect = true;
                ofd.Title = "选择要上传到远程主机的文件";
                if (ofd.ShowDialog(this) == DialogResult.OK && ofd.FileNames.Length > 0)
                {
                    UploadFilesAsync(ofd.FileNames);
                }
            }
        }

        private void UploadFilesAsync(string[] paths)
        {
            SetBusy(true);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    for (int i = 0; i < paths.Length; i++)
                    {
                        string path = paths[i];
                        if (!File.Exists(path)) continue;
                        string name = Path.GetFileName(path);
                        SetStatus(string.Format("正在上传 ({0}/{1}): {2}", i + 1, paths.Length, name));
                        _client.UploadFile(path, delegate(long sent, long total)
                        {
                            int pct = total > 0 ? (int)Math.Min(100, (sent * 100) / total) : 100;
                            SafeUi(delegate { _progressBar.Value = pct; });
                        });
                    }
                    SetStatus("上传完成");
                    RefreshFilesAsync();
                }
                catch (Exception ex)
                {
                    SetStatus("上传失败: " + ex.Message);
                }
                finally
                {
                    SetBusy(false);
                }
            });
        }

        private void OnDownloadClick(object sender, EventArgs e)
        {
            if (_listView.SelectedItems.Count == 0) return;
            SharedFileItem item = _listView.SelectedItems[0].Tag as SharedFileItem;
            if (item == null) return;

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.FileName = item.name;
                sfd.Title = "保存下载的文件";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;

                string savePath = sfd.FileName;
                SetBusy(true);
                SetStatus("正在下载: " + item.name);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        _client.DownloadFile(item.name, savePath, delegate(long recv, long total)
                        {
                            int pct = total > 0 ? (int)Math.Min(100, (recv * 100) / total) : 50;
                            SafeUi(delegate { _progressBar.Value = pct; });
                        });
                        SetStatus("下载完成: " + savePath);
                    }
                    catch (Exception ex)
                    {
                        SetStatus("下载失败: " + ex.Message);
                    }
                    finally
                    {
                        SetBusy(false);
                    }
                });
            }
        }

        private void OnDeleteClick(object sender, EventArgs e)
        {
            if (_listView.SelectedItems.Count == 0) return;
            SharedFileItem item = _listView.SelectedItems[0].Tag as SharedFileItem;
            if (item == null) return;

            if (MessageBox.Show(this, "确定删除远程文件 \"" + item.name + "\" 吗？", "确认删除",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    _client.DeleteRemoteFile(item.name);
                    RefreshFilesAsync();
                }
                catch (Exception ex)
                {
                    SetStatus("删除失败: " + ex.Message);
                }
            });
        }

        private void SetBusy(bool busy)
        {
            SafeUi(delegate
            {
                _btnUpload.Enabled = !busy;
                _btnDownload.Enabled = !busy;
                _btnDelete.Enabled = !busy;
                if (!busy) _progressBar.Value = 0;
            });
        }

        private void SetStatus(string text)
        {
            SafeUi(delegate { _statusLabel.Text = text; });
        }

        private void SafeUi(Action act)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(act);
                else act();
            }
            catch { }
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1048576) return string.Format("{0:F1} KB", bytes / 1024.0);
            if (bytes < 1073741824) return string.Format("{0:F2} MB", bytes / 1048576.0);
            return string.Format("{0:F2} GB", bytes / 1073741824.0);
        }
    }
}
