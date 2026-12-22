using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace EmptyFolderFinder.Core
{
    public sealed class RemoveReport
    {
        public int Removed;
        /// <summary>Folders removed including the empty folders inside them.</summary>
        public int RemovedTotal;
        public int NoLongerEmpty;
        public int Missing;
        public int Skipped;
        public int Failed;
        public int NotRemoved => NoLongerEmpty + Missing + Skipped + Failed;
        public List<string> RemovedPaths = new List<string>();
    }

    /// <summary>
    /// Moves the chosen empty folders one by one, but only after checking again that each is still empty (no
    /// files, no links) and lies inside the chosen folder. The chosen folder itself is never removed.
    /// <paramref name="delete"/> does the removal (the app passes the Recycle Bin call; tests pass a stand-in).
    /// </summary>
    public static class SafeRemover
    {
        public static RemoveReport Remove(string root, IEnumerable<EmptyFolder> folders, bool ignoreJunk, Action<string> delete, CancellationToken token)
        {
            var report = new RemoveReport();
            var rootFull = Path.GetFullPath(root.Trim()).TrimEnd('\\');
            foreach (var f in folders)
            {
                token.ThrowIfCancellationRequested();
                string full;
                try { full = Path.GetFullPath(f.FullPath).TrimEnd('\\'); }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { report.Skipped++; continue; }
                if (string.Equals(full, rootFull, StringComparison.OrdinalIgnoreCase) ||
                    !full.StartsWith(rootFull + "\\", StringComparison.OrdinalIgnoreCase)) { report.Skipped++; continue; }
                if (!Directory.Exists(full)) { report.Missing++; continue; }
                if (!EmptyScanner.IsStillEmpty(full, ignoreJunk, token)) { report.NoLongerEmpty++; continue; }
                try
                {
                    delete(full);
                    report.Removed++;
                    report.RemovedTotal += 1 + f.EmptySubfolders;
                    report.RemovedPaths.Add(f.FullPath);
                }
                catch (Exception ex) when (!(ex is OperationCanceledException)) { report.Failed++; }
            }
            return report;
        }
    }
}
