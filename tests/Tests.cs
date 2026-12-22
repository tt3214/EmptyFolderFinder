using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using EmptyFolderFinder.Core;
using EmptyFolderFinder.Sys;

namespace EmptyFolderFinder.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static readonly List<string> Failures = new List<string>();
        private static readonly CancellationToken None = CancellationToken.None;

        private static int Main(string[] args)
        {
            var live = args.Contains("--live");

            Run("SizeFormat", () =>
            {
                var c = System.Globalization.CultureInfo.InvariantCulture;
                Assert(SizeFormat.Format(0, c) == "0 bytes" && SizeFormat.Format(1, c) == "1 byte" && SizeFormat.Format(1536, c) == "1.5 KB");
                Assert(SizeFormat.Format(1048575, c) == "1.0 MB");
            });

            // ---- folder guard ----
            Run("FolderGuard refuses Windows drive root, Windows, Program Files, ProgramData and below", () =>
            {
                var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                Assert(FolderGuard.WhyProtected(Path.GetPathRoot(win)) != null, "drive root");
                Assert(FolderGuard.WhyProtected(Path.GetPathRoot(win) + ".") != null, "drive root with dot");
                Assert(FolderGuard.WhyProtected(win) != null && FolderGuard.WhyProtected(win.ToUpperInvariant() + "\\System32") != null);
                Assert(FolderGuard.WhyProtected(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) != null);
                Assert(FolderGuard.WhyProtected(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + "\\Some App") != null);
                Assert(FolderGuard.WhyProtected(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)) != null);
                Assert(FolderGuard.WhyProtected(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)) != null);
                Assert(FolderGuard.WhyProtected(win + "\\..\\Windows\\Temp") != null, "dot-dot path");
            });
            Run("FolderGuard allows user folders and rejects junk", () =>
            {
                Assert(FolderGuard.WhyProtected(Path.GetTempPath()) == null);
                Assert(FolderGuard.WhyProtected(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)) == null);
                Assert(FolderGuard.WhyProtected("") != null && FolderGuard.WhyProtected("   ") != null && FolderGuard.WhyProtected(null) != null);
                Assert(FolderGuard.WhyProtected("bad|path?") != null);
                // look-alike name must not match by prefix
                Assert(FolderGuard.WhyProtected(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "Old") == null);
            });

            // ---- scanning ----
            Run("Empty branch is reported once, at its top, with the count of folders inside", () =>
            {
                using (var t = new Temp())
                {
                    t.Dir("a\\b\\c"); t.Dir("a\\d"); t.Dir("x"); t.File("keep\\f.txt", Bytes(10, 1));
                    var r = Scan(t);
                    Assert(r.Folders.Count == 2, "count " + r.Folders.Count);
                    var a = r.Folders.Single(f => f.RelativePath == "a");
                    Assert(a.EmptySubfolders == 3, "inside " + a.EmptySubfolders);
                    Assert(r.Folders.Single(f => f.RelativePath == "x").EmptySubfolders == 0);
                    Assert(r.TotalEmpty == 5 && a.FullPath == Path.Combine(t.Root, "a") && a.ModifiedUtc > DateTime.UtcNow.AddHours(-1));
                }
            });
            Run("A folder with a file anywhere inside is not empty, but its empty siblings are listed", () =>
            {
                using (var t = new Temp())
                {
                    t.File("a\\b\\c\\deep.txt", Bytes(5, 2)); t.Dir("a\\b\\empty"); t.Dir("a\\other");
                    var r = Scan(t);
                    var names = r.Folders.Select(f => f.RelativePath).OrderBy(x => x).ToArray();
                    Assert(names.SequenceEqual(new[] { "a\\b\\empty", "a\\other" }), string.Join("|", names));
                }
            });
            Run("The chosen folder is never listed, even when it is entirely empty", () =>
            {
                using (var t = new Temp())
                {
                    Assert(Scan(t).Folders.Count == 0);
                    t.Dir("only");
                    var r = Scan(t);
                    Assert(r.Folders.Count == 1 && r.Folders[0].RelativePath == "only");
                }
            });
            Run("A zero-byte file or a hidden file makes its folder not empty", () =>
            {
                using (var t = new Temp())
                {
                    t.File("z\\zero", new byte[0]);
                    var h = t.File("h\\hidden", Bytes(3, 3)); File.SetAttributes(h, FileAttributes.Hidden);
                    Assert(Scan(t).Folders.Count == 0);
                }
            });
            Run("desktop.ini / Thumbs.db / .DS_Store: not empty by default, empty with the option", () =>
            {
                using (var t = new Temp())
                {
                    t.File("a\\desktop.ini", Bytes(4, 1)); t.File("b\\THUMBS.DB", Bytes(4, 1)); t.File("c\\.DS_Store", Bytes(4, 1));
                    t.File("d\\desktop.ini", Bytes(4, 1)); t.File("d\\real.txt", Bytes(4, 1));
                    Assert(Scan(t).Folders.Count == 0, "default");
                    var r = EmptyScanner.Run(t.Root, new ScanOptions { IgnoreJunkFiles = true }, null, None);
                    Assert(r.Folders.Select(f => f.RelativePath).OrderBy(x => x).SequenceEqual(new[] { "a", "b", "c" }), string.Join("|", r.Folders.Select(f => f.RelativePath)));
                    Assert(!EmptyScanner.IsStillEmpty(Path.Combine(t.Root, "d"), true, None));
                    Assert(EmptyScanner.IsStillEmpty(Path.Combine(t.Root, "a"), true, None) && !EmptyScanner.IsStillEmpty(Path.Combine(t.Root, "a"), false, None));
                }
            });
            Run("Junctions are not followed and make their folder not empty", () =>
            {
                using (var t = new Temp())
                {
                    t.Dir("target\\inner"); t.Dir("holder");
                    var link = Path.Combine(t.Root, "holder", "link");
                    if (!MakeJunction(link, Path.Combine(t.Root, "target"))) { Console.WriteLine("    (junction could not be created, skipped)"); return; }
                    t.Dir("loop"); MakeJunction(Path.Combine(t.Root, "loop", "back"), t.Root);
                    var r = Scan(t);
                    var names = r.Folders.Select(f => f.RelativePath).ToArray();
                    Assert(names.SequenceEqual(new[] { "target" }), "listed: " + string.Join("|", names));
                    Assert(r.Folders[0].EmptySubfolders == 1);
                    Assert(r.LinksSkipped >= 2, "links " + r.LinksSkipped);
                    Assert(!EmptyScanner.IsStillEmpty(Path.Combine(t.Root, "holder"), false, None) && !EmptyScanner.IsStillEmpty(link, false, None));
                    DeleteJunction(link); DeleteJunction(Path.Combine(t.Root, "loop", "back"));
                }
            });
            Run("Unreadable folder is counted and treated as not empty", () =>
            {
                using (var t = new Temp())
                {
                    t.Dir("locked"); t.Dir("fine");
                    var locked = Path.Combine(t.Root, "locked");
                    var di = new DirectoryInfo(locked);
                    var acl = di.GetAccessControl();
                    var user = System.Security.Principal.WindowsIdentity.GetCurrent().User;
                    var rule = new System.Security.AccessControl.FileSystemAccessRule(user, System.Security.AccessControl.FileSystemRights.ListDirectory, System.Security.AccessControl.AccessControlType.Deny);
                    acl.AddAccessRule(rule); di.SetAccessControl(acl);
                    try
                    {
                        var r = Scan(t);
                        Assert(r.Folders.Select(f => f.RelativePath).SequenceEqual(new[] { "fine" }), string.Join("|", r.Folders.Select(f => f.RelativePath)));
                        Assert(r.Unreadable == 1, "unreadable " + r.Unreadable);
                    }
                    finally { acl.RemoveAccessRule(rule); di.SetAccessControl(acl); }
                }
            });
            Run("Missing folder throws; cancellation stops the scan; progress counts folders", () =>
            {
                Throws<DirectoryNotFoundException>(() => EmptyScanner.Run(Path.Combine(Path.GetTempPath(), "nope_" + Guid.NewGuid().ToString("N")), new ScanOptions(), null, None));
                using (var t = new Temp())
                {
                    t.Dir("a\\b");
                    var cts = new CancellationTokenSource(); cts.Cancel();
                    Throws<OperationCanceledException>(() => EmptyScanner.Run(t.Root, new ScanOptions(), null, cts.Token));
                    var p = new ScanProgress();
                    var r = EmptyScanner.Run(t.Root, new ScanOptions(), p, None);
                    Assert(p.Checked == 3 && r.FoldersChecked == 3, "checked " + p.Checked);
                }
            });
            Run("Non-ASCII and spaced names", () =>
            {
                using (var t = new Temp())
                {
                    t.Dir("Foto\u00ad s \u00e4\u00f6\u00fc\\\u65e5\u672c"); 
                    var r = Scan(t);
                    Assert(r.Folders.Count == 1 && r.Folders[0].EmptySubfolders == 1);
                }
            });

            // ---- safe removal ----
            Run("Removal moves only folders that are still empty, then reports", () =>
            {
                using (var t = new Temp())
                {
                    t.Dir("a\\b"); t.Dir("gone"); t.Dir("filled"); t.Dir("linked");
                    var r = Scan(t);
                    Assert(r.Folders.Count == 4);
                    t.File("filled\\new.txt", Bytes(3, 9));                 // something was put in after the scan
                    Directory.Delete(Path.Combine(t.Root, "gone"));            // vanished after the scan
                    var deleted = new List<string>();
                    var rep = SafeRemover.Remove(t.Root, r.Folders, false, deleted.Add, None);
                    Assert(rep.Removed == 2 && rep.NoLongerEmpty == 1 && rep.Missing == 1, rep.Removed + "/" + rep.NoLongerEmpty + "/" + rep.Missing);
                    Assert(rep.RemovedTotal == 3, "total " + rep.RemovedTotal);
                    Assert(deleted.Count == 2 && !deleted.Any(d => d.EndsWith("filled")));
                }
            });
            Run("Removal re-checks for links added after the scan", () =>
            {
                using (var t = new Temp())
                {
                    t.Dir("a"); t.Dir("real");
                    var r = Scan(t);
                    var a = r.Folders.Single(f => f.RelativePath == "a");
                    if (!MakeJunction(Path.Combine(t.Root, "a", "lnk"), Path.Combine(t.Root, "real"))) { Console.WriteLine("    (junction could not be created, skipped)"); return; }
                    var deleted = new List<string>();
                    var rep = SafeRemover.Remove(t.Root, new[] { a }, false, deleted.Add, None);
                    Assert(rep.NoLongerEmpty == 1 && deleted.Count == 0);
                    DeleteJunction(Path.Combine(t.Root, "a", "lnk"));
                }
            });
            Run("Removal never touches the chosen folder or anything outside it", () =>
            {
                using (var t = new Temp())
                using (var other = new Temp())
                {
                    t.Dir("in");
                    var deleted = new List<string>();
                    var forged = new[]
                    {
                        new EmptyFolder { FullPath = t.Root },
                        new EmptyFolder { FullPath = t.Root + "\\" },
                        new EmptyFolder { FullPath = other.Root },
                        new EmptyFolder { FullPath = t.Root + "\\..\\" + Path.GetFileName(other.Root) },
                        new EmptyFolder { FullPath = t.Root + "Extra" },
                    };
                    var rep = SafeRemover.Remove(t.Root, forged, false, deleted.Add, None);
                    Assert(deleted.Count == 0 && rep.Skipped == 5 && rep.Removed == 0, "skipped " + rep.Skipped);
                }
            });
            Run("Removal: failing delete is counted and the rest continue; cancel stops", () =>
            {
                using (var t = new Temp())
                {
                    t.Dir("a"); t.Dir("b"); t.Dir("c");
                    var r = Scan(t);
                    var n = 0;
                    var rep = SafeRemover.Remove(t.Root, r.Folders, false, p => { if (n++ == 0) throw new IOException("locked"); }, None);
                    Assert(rep.Failed == 1 && rep.Removed == 2);
                    var cts = new CancellationTokenSource(); cts.Cancel();
                    Throws<OperationCanceledException>(() => SafeRemover.Remove(t.Root, r.Folders, false, p => { }, cts.Token));
                }
            });
            Run("Removal with the junk option re-checks with the same option", () =>
            {
                using (var t = new Temp())
                {
                    t.File("a\\desktop.ini", Bytes(4, 1));
                    var r = EmptyScanner.Run(t.Root, new ScanOptions { IgnoreJunkFiles = true }, null, None);
                    var d1 = new List<string>();
                    Assert(SafeRemover.Remove(t.Root, r.Folders, false, d1.Add, None).NoLongerEmpty == 1 && d1.Count == 0);
                    Assert(SafeRemover.Remove(t.Root, r.Folders, true, d1.Add, None).Removed == 1 && d1.Count == 1);
                }
            });
            Run("Sample data is a valid, made-up result", () =>
            {
                var r = SampleData.Result();
                Assert(r.Folders.Count >= 5 && r.Folders.All(f => f.FullPath.StartsWith(@"C:\Sample\")) && r.TotalEmpty > r.Folders.Count);
            });

            if (live)
            {
                Run("LIVE: RecycleBin.Send moves one empty temp folder to the Recycle Bin (folder leaves its parent)", () =>
                {
                    using (var t = new Temp())
                    {
                        t.Dir("EmptyFolderFinder test dummy " + Guid.NewGuid().ToString("N") + "\\inner"); t.Dir("stay");
                        var r = Scan(t);
                        var one = r.Folders.Single(f => f.RelativePath.StartsWith("EmptyFolderFinder test dummy"));
                        var rep = SafeRemover.Remove(t.Root, new[] { one }, false, RecycleBin.Send, None);
                        Assert(rep.Removed == 1, "removed " + rep.Removed);
                        Assert(!Directory.Exists(one.FullPath) && Directory.Exists(Path.Combine(t.Root, "stay")), "gone/kept");
                    }
                });
            }

            Console.WriteLine();
            Console.WriteLine(_passed + " passed, " + Failures.Count + " failed" + (live ? " (live included)" : ""));
            foreach (var f in Failures) Console.WriteLine("  FAIL " + f);
            return Failures.Count == 0 ? 0 : 1;
        }

        private static ScanResult Scan(Temp t) => EmptyScanner.Run(t.Root, new ScanOptions(), null, None);

        private static byte[] Bytes(int n, int seed)
        {
            var r = new Random(seed); var b = new byte[n]; r.NextBytes(b); return b;
        }

        private static bool MakeJunction(string link, string target)
        {
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (var p = System.Diagnostics.Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); return p.ExitCode == 0; }
        }

        private static void DeleteJunction(string link) { try { Directory.Delete(link); } catch (IOException) { } }

        private sealed class Temp : IDisposable
        {
            public readonly string Root = Path.Combine(Path.GetTempPath(), "EmptyFinderTest_" + Guid.NewGuid().ToString("N"));
            public Temp() { Directory.CreateDirectory(Root); }
            public void Dir(string rel) { Directory.CreateDirectory(Path.Combine(Root, rel)); }
            public string File(string rel, byte[] data)
            {
                var p = Path.Combine(Root, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                System.IO.File.WriteAllBytes(p, data);
                return p;
            }
            public void Dispose()
            {
                try
                {
                    // junctions must go first so nothing outside the temp folder could ever be touched
                    foreach (var d in Directory.GetDirectories(Root, "*", SearchOption.AllDirectories).ToList())
                        if (Directory.Exists(d) && (new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0) Directory.Delete(d);
                    foreach (var f in Directory.GetFiles(Root, "*", SearchOption.AllDirectories)) System.IO.File.SetAttributes(f, FileAttributes.Normal);
                    Directory.Delete(Root, true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Console.WriteLine("    (temp cleanup issue: " + ex.Message + ")"); }
            }
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine("ok   " + name); }
            catch (Exception ex) { Failures.Add(name + ": " + ex.Message); Console.WriteLine("FAIL " + name + ": " + ex.Message); }
        }

        private static void Assert(bool condition, string message = "assertion failed") { if (!condition) throw new Exception(message); }

        private static void Throws<T>(Action a) where T : Exception
        {
            try { a(); } catch (T) { return; }
            throw new Exception("expected " + typeof(T).Name);
        }
    }
}
