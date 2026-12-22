using System;
using System.Collections.Generic;
using System.Threading;

namespace EmptyFolderFinder.Core
{
    public sealed class ScanOptions
    {
        /// <summary>Treat folders holding only desktop.ini, Thumbs.db or .DS_Store as empty.</summary>
        public bool IgnoreJunkFiles;
    }

    public sealed class EmptyFolder
    {
        public string FullPath;
        /// <summary>Path relative to the chosen folder.</summary>
        public string RelativePath;
        public DateTime ModifiedUtc;
        /// <summary>Empty folders inside this one (not counting itself).</summary>
        public int EmptySubfolders;
    }

    /// <summary>Live numbers the screen reads while the scan runs on another thread.</summary>
    public sealed class ScanProgress
    {
        private long _checked;
        private long _unreadable;
        public volatile string Current = "";
        public long Checked => Interlocked.Read(ref _checked);
        public long Unreadable => Interlocked.Read(ref _unreadable);
        internal void Step() => Interlocked.Increment(ref _checked);
        internal void AddUnreadable() => Interlocked.Increment(ref _unreadable);
    }

    public sealed class ScanResult
    {
        /// <summary>Only the top-most empty folder of each empty branch.</summary>
        public List<EmptyFolder> Folders = new List<EmptyFolder>();
        public long FoldersChecked;
        public long Unreadable;
        public long LinksSkipped;
        /// <summary>All empty folders, including those inside a listed one.</summary>
        public int TotalEmpty
        {
            get { var n = 0; foreach (var f in Folders) n += 1 + f.EmptySubfolders; return n; }
        }
    }
}
