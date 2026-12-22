using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Threading;

namespace EmptyFolderFinder.Core
{
    /// <summary>
    /// Finds empty folders. A folder is empty when it holds no files and every sub-folder is empty. A link
    /// (junction or symbolic link) is never followed and makes its folder NOT empty. A folder that cannot be
    /// read is counted and treated as not empty.
    /// </summary>
    public static class EmptyScanner
    {
        private static readonly string[] JunkNames = { "desktop.ini", "thumbs.db", ".ds_store" };

        public static bool IsJunkName(string name)
        {
            foreach (var j in JunkNames) if (string.Equals(name, j, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsReadProblem(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException ||
            ex is ArgumentException || ex is NotSupportedException;

        public static ScanResult Run(string folder, ScanOptions options, ScanProgress progress, CancellationToken token)
        {
            var root = Path.GetFullPath(folder.Trim());
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException("The folder was not found.");
            root = root.TrimEnd('\\');
            var result = new ScanResult();
            Visit(new DirectoryInfo(root), root, true, options ?? new ScanOptions(), progress, token, result);
            result.Folders.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
            return result;
        }

        /// <summary>Returns the number of empty folders inside <paramref name="dir"/> when it is empty, otherwise -1.</summary>
        private static int Visit(DirectoryInfo dir, string root, bool isRoot, ScanOptions o, ScanProgress progress, CancellationToken token, ScanResult result)
        {
            token.ThrowIfCancellationRequested();
            if (progress != null) { progress.Current = dir.FullName; progress.Step(); }
            result.FoldersChecked++;
            var emptyChildren = new List<KeyValuePair<DirectoryInfo, int>>();
            var empty = true;
            IEnumerator<FileSystemInfo> en = null;
            try { en = dir.EnumerateFileSystemInfos().GetEnumerator(); }
            catch (Exception ex) when (IsReadProblem(ex)) { result.Unreadable++; progress?.AddUnreadable(); empty = false; }
            if (en != null)
            {
                using (en)
                {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        FileSystemInfo info;
                        try
                        {
                            if (!en.MoveNext()) break;
                            info = en.Current;
                        }
                        catch (Exception ex) when (IsReadProblem(ex)) { result.Unreadable++; progress?.AddUnreadable(); empty = false; break; }
                        FileAttributes attrs;
                        try { attrs = info.Attributes; }
                        catch (Exception ex) when (IsReadProblem(ex)) { empty = false; continue; }
                        if ((attrs & FileAttributes.ReparsePoint) != 0) { result.LinksSkipped++; empty = false; continue; }
                        if ((attrs & FileAttributes.Directory) != 0)
                        {
                            var sub = Visit((DirectoryInfo)info, root, false, o, progress, token, result);
                            if (sub >= 0) emptyChildren.Add(new KeyValuePair<DirectoryInfo, int>((DirectoryInfo)info, sub));
                            else empty = false;
                        }
                        else if (!(o.IgnoreJunkFiles && IsJunkName(info.Name))) empty = false;
                    }
                }
            }
            if (empty && !isRoot)
            {
                var n = 0;
                foreach (var c in emptyChildren) n += 1 + c.Value;
                return n;
            }
            // This folder stays (not empty, or it is the chosen folder): its empty children are the top of their branches.
            foreach (var c in emptyChildren)
            {
                var full = c.Key.FullPath();
                DateTime modified;
                try { modified = c.Key.LastWriteTimeUtc; } catch (Exception ex) when (IsReadProblem(ex)) { modified = DateTime.MinValue; }
                result.Folders.Add(new EmptyFolder
                {
                    FullPath = full,
                    RelativePath = full.Length > root.Length + 1 ? full.Substring(root.Length + 1) : c.Key.Name,
                    ModifiedUtc = modified,
                    EmptySubfolders = c.Value,
                });
            }
            return -1;
        }

        private static string FullPath(this DirectoryInfo d) => d.FullName.TrimEnd('\\');

        /// <summary>True only when the folder exists, is not a link, holds no files (other than ignored junk) and no links, and every sub-folder passes the same test.</summary>
        public static bool IsStillEmpty(string path, bool ignoreJunk, CancellationToken token)
        {
            try
            {
                var d = new DirectoryInfo(path);
                if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                foreach (var info in d.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                    if ((info.Attributes & FileAttributes.Directory) != 0) { if (!IsStillEmpty(info.FullName, ignoreJunk, token)) return false; }
                    else if (!(ignoreJunk && IsJunkName(info.Name))) return false;
                }
                return true;
            }
            catch (Exception ex) when (IsReadProblem(ex)) { return false; }
        }
    }
}
