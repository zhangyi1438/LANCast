using System;
using System.Collections.Generic;
using System.IO;
using LanCast.Models;

namespace LanCast.Core
{
    public class FileTransferService
    {
        private string _sharedFolder;

        public string SharedFolder
        {
            get { return _sharedFolder; }
            set
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    _sharedFolder = value;
                    EnsureDirectory();
                }
            }
        }

        public FileTransferService(string folder)
        {
            _sharedFolder = string.IsNullOrWhiteSpace(folder)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SharedFiles")
                : folder;
            EnsureDirectory();
        }

        public void EnsureDirectory()
        {
            try
            {
                if (!Directory.Exists(_sharedFolder))
                {
                    Directory.CreateDirectory(_sharedFolder);
                }
            }
            catch { }
        }

        public List<SharedFileItem> ListFiles()
        {
            EnsureDirectory();
            List<SharedFileItem> list = new List<SharedFileItem>();
            try
            {
                DirectoryInfo di = new DirectoryInfo(_sharedFolder);
                FileInfo[] files = di.GetFiles();
                Array.Sort(files, delegate(FileInfo a, FileInfo b)
                {
                    return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
                });
                for (int i = 0; i < files.Length; i++)
                {
                    FileInfo fi = files[i];
                    list.Add(new SharedFileItem
                    {
                        name = fi.Name,
                        size = fi.Length,
                        modified = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")
                    });
                }
            }
            catch { }
            return list;
        }

        public string ResolveSafePath(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return null;
            string clean = Path.GetFileName(fileName.Trim());
            if (string.IsNullOrWhiteSpace(clean) || clean == "." || clean == "..")
            {
                return null;
            }
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++)
            {
                clean = clean.Replace(invalid[i], '_');
            }
            EnsureDirectory();
            string full = Path.GetFullPath(Path.Combine(_sharedFolder, clean));
            string root = Path.GetFullPath(_sharedFolder);
            if (!root.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                root += Path.DirectorySeparatorChar;
            }
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            return full;
        }

        public bool DeleteFile(string fileName)
        {
            string path = ResolveSafePath(fileName);
            if (path == null || !File.Exists(path)) return false;
            try
            {
                File.Delete(path);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
