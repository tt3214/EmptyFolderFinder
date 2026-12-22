using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using EmptyFolderFinder.Core;
using EmptyFolderFinder.Sys;
using WUH.Shared;

namespace EmptyFolderFinder.UI
{
    public sealed class MainForm : UtilityForm
    {
        private const string AppName = "Empty Folder Finder";
        private readonly bool _sample;
        private readonly StatusPanel _status;
        private readonly TextBox _folder;
        private readonly Button _choose, _find, _cancel, _recycle, _selectAll, _selectNone, _openLocation;
        private readonly CheckBox _junk;
        private readonly ThemedListView _list;
        private readonly Label _summary;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 200 };
        private CancellationTokenSource _cts;
        private ScanProgress _progress;
        private ScanResult _result;
        private string _root = "";
        private bool _ignoreJunk;
        private bool _busy;
        private bool _updating;

        public MainForm(string[] args) : base(AppName, "Find empty folders and move the ones you choose to the Recycle Bin.", 760)
        {
            _sample = Environment.GetEnvironmentVariable("WUH_SAMPLE") == "1";

            Root.Controls.Add(FieldLabel("Folder to search"));
            var pick = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(2), 0, S(6)) };
            _folder = new TextBox
            {
                Width = S(440), Font = new Font("Segoe UI", 10f), BackColor = Theme.InputBackground, ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, S(4), S(8), 0), AccessibleName = "Folder to search",
            };
            _choose = SecondaryButton("Choose folder...", 130);
            _choose.Margin = new Padding(0, 0, S(8), 0);
            _find = PrimaryButton("Find empty folders", 150);
            _find.Margin = new Padding(0, 0, S(8), 0);
            _cancel = SecondaryButton("Cancel", 80);
            _cancel.Margin = Padding.Empty;
            _cancel.Visible = false;
            pick.Controls.AddRange(new Control[] { _folder, _choose, _find, _cancel });
            Root.Controls.Add(pick);

            _junk = Option("Treat folders containing only desktop.ini / Thumbs.db / .DS_Store as empty");
            _junk.Margin = new Padding(0, 0, 0, S(4));
            Root.Controls.Add(_junk);

            _status = NewStatusPanel();
            _status.Visible = false;
            Root.Controls.Add(_status);

            _list = new ThemedListView(Theme)
            {
                Size = new Size(ContentWidth, S(260)), Margin = new Padding(0, S(2), 0, S(6)),
                MultiSelect = true, AccessibleName = "Empty folders", ShowItemToolTips = true,
            };
            _list.Columns.Add("Empty folder", S(400));
            _list.Columns.Add("Empty folders inside", S(150));
            _list.Columns.Add("Modified", S(150));
            _list.SelectedIndexChanged += (s, e) => { if (!_updating) UpdateButtons(); };
            _list.DoubleClick += (s, e) => OpenLocation();
            _list.ClientSizeChanged += (s, e) => BeginInvoke((Action)FitLastColumn);
            Root.Controls.Add(_list);

            var helpers = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, S(4)) };
            _selectAll = SecondaryButton("Select all", 110);
            _selectNone = SecondaryButton("Select none", 110);
            _openLocation = SecondaryButton("Open folder location", 180);
            _selectAll.Margin = _selectNone.Margin = new Padding(0, 0, S(8), 0);
            _openLocation.Margin = Padding.Empty;
            helpers.Controls.AddRange(new Control[] { _selectAll, _selectNone, _openLocation });
            Root.Controls.Add(helpers);

            _summary = new Label { AutoSize = true, ForeColor = Theme.MutedText, Font = new Font("Segoe UI", 8.75f), Margin = new Padding(0, S(2), 0, S(10)), UseMnemonic = false };
            Root.Controls.Add(_summary);

            _recycle = PrimaryButton("Move selected to Recycle Bin", 230);
            var close = SecondaryButton("Close");
            Root.Controls.Add(ButtonRow(close, _recycle));
            Root.Controls.Add(FooterLabel("Version " + Version + "  -  Folders are only moved to the Recycle Bin, never deleted for good, and the folder you choose is never removed. Nothing is sent over the internet."));

            _choose.Click += (s, e) => ChooseFolder();
            _find.Click += (s, e) => StartSearch();
            _cancel.Click += (s, e) => _cts?.Cancel();
            _selectAll.Click += (s, e) => SetAllSelected(true);
            _selectNone.Click += (s, e) => SetAllSelected(false);
            _openLocation.Click += (s, e) => OpenLocation();
            _recycle.Click += (s, e) => RecycleSelected();
            close.Click += (s, e) => Close();
            _folder.KeyPress += (s, e) => { if (e.KeyChar == (char)Keys.Enter) { e.Handled = true; StartSearch(); } };
            _timer.Tick += (s, e) => ShowProgress();
            Disposed += (s, e) => _timer.Dispose();
            FormClosing += (s, e) => _cts?.Cancel();
            AcceptButton = _find;
            CancelButton = close;
            UpdateButtons();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_sample)
            {
                _folder.Text = @"C:\Sample";
                _root = @"C:\Sample";
                _result = SampleData.Result();
                ShowResult();
                SetAllSelected(true);
            }
            else _folder.Focus();
            FitLastColumn();
        }

        /// <summary>Last column takes the space the others leave, so there is never a horizontal scrollbar.</summary>
        private void FitLastColumn()
        {
            if (_list.Columns.Count == 0 || !_list.IsHandleCreated) return;
            var others = 0;
            for (var i = 0; i < _list.Columns.Count - 1; i++) others += _list.Columns[i].Width;
            _list.Columns[_list.Columns.Count - 1].Width = Math.Max(S(60), _list.ClientSize.Width - others - 1);
        }

        private void ChooseFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Choose the folder to search for empty folders", ShowNewFolderButton = false })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) _folder.Text = dialog.SelectedPath;
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _find.Enabled = _choose.Enabled = _folder.Enabled = _junk.Enabled = !busy;
            _cancel.Visible = busy;
            UseWaitCursor = false;
            UpdateButtons();
        }

        private void StartSearch()
        {
            if (_busy) return;
            var path = _folder.Text.Trim();
            var why = FolderGuard.WhyProtected(path);
            if (why != null) { _status.Show(StatusKind.Warning, "This folder cannot be searched.", why); _status.Visible = true; return; }
            if (!Directory.Exists(path)) { _status.Show(StatusKind.Warning, "That folder was not found.", "Check the path or choose the folder again."); _status.Visible = true; return; }

            var options = new ScanOptions { IgnoreJunkFiles = _junk.Checked };
            _ignoreJunk = _junk.Checked;
            _list.Items.Clear();
            _result = null;
            _root = Path.GetFullPath(path).TrimEnd('\\');
            _cts = new CancellationTokenSource();
            _progress = new ScanProgress();
            var cts = _cts;
            var progress = _progress;
            SetBusy(true);
            ShowProgress();
            _timer.Start();
            if (_sample) { _timer.Stop(); _result = SampleData.Result(); SetBusy(false); ShowResult(); return; }
            Task.Run(() => EmptyScanner.Run(_root, options, progress, cts.Token)).ContinueWith(t =>
            {
                try { BeginInvoke((Action)(() => SearchFinished(t, cts))); } catch (InvalidOperationException) { }
            });
        }

        private void SearchFinished(Task<ScanResult> t, CancellationTokenSource cts)
        {
            _timer.Stop();
            cts.Dispose();
            SetBusy(false);
            if (t.IsCanceled || (t.IsFaulted && t.Exception.InnerExceptions.OfType<OperationCanceledException>().Any()))
            {
                _status.Show(StatusKind.Info, "Search cancelled.", "Nothing was changed.");
                _status.Visible = true;
                return;
            }
            if (t.IsFaulted)
            {
                var ex = t.Exception.GetBaseException();
                _status.Show(StatusKind.Error, "The search could not finish.", ex is DirectoryNotFoundException ? "The folder was not found." : "Windows reported a problem reading the folder.");
                _status.Visible = true;
                return;
            }
            _result = t.Result;
            ShowResult();
        }

        private void ShowProgress()
        {
            var p = _progress;
            if (p == null) return;
            var detail = "Now in: " + Shorten(p.Current, 90) + (p.Unreadable > 0 ? "  (" + p.Unreadable + " unreadable)" : "");
            _status.Show(StatusKind.Progress, "Checking folders... " + p.Checked.ToString("N0") + " so far", detail);
            _status.Visible = true;
        }

        private static string Shorten(string s, int max) => string.IsNullOrEmpty(s) || s.Length <= max ? (s ?? "") : "..." + s.Substring(s.Length - max + 3);

        private void ShowResult()
        {
            _updating = true;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var f in _result.Folders)
            {
                var item = new ListViewItem(f.RelativePath) { Tag = f, ToolTipText = f.FullPath };
                item.SubItems.Add(f.EmptySubfolders == 0 ? "-" : f.EmptySubfolders.ToString("N0"));
                item.SubItems.Add(f.ModifiedUtc.ToLocalTime().ToString("g"));
                _list.Items.Add(item);
            }
            _list.EndUpdate();
            FitLastColumn();
            _updating = false;

            var skipped = new List<string>();
            if (_result.Unreadable > 0) skipped.Add(SizeFormat.Count(_result.Unreadable, "folder", "folders") + " could not be opened");
            if (_result.LinksSkipped > 0) skipped.Add(SizeFormat.Count(_result.LinksSkipped, "link", "links") + " not followed");
            var detail = skipped.Count > 0 ? " Skipped: " + string.Join(", ", skipped) + "." : "";
            var checkedText = "Checked " + SizeFormat.Count(_result.FoldersChecked, "folder", "folders") + ".";
            if (_result.Folders.Count == 0)
                _status.Show(StatusKind.Success, "No empty folders found.", checkedText + detail);
            else
                _status.Show(StatusKind.Info,
                    SizeFormat.Count(_result.Folders.Count, "empty folder", "empty folders") + " to review (" + SizeFormat.Count(_result.TotalEmpty, "folder", "folders") + " counting those inside).",
                    checkedText + detail);
            _status.Visible = true;
            UpdateButtons();
        }

        private List<EmptyFolder> SelectedFolders() => _list.SelectedItems.Cast<ListViewItem>().Select(i => i.Tag).OfType<EmptyFolder>().ToList();

        private void SetAllSelected(bool on)
        {
            _updating = true;
            _list.BeginUpdate();
            foreach (ListViewItem i in _list.Items) i.Selected = on;
            _list.EndUpdate();
            _updating = false;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            var has = _result != null && _result.Folders.Count > 0 && !_busy;
            var sel = SelectedFolders();
            _selectAll.Enabled = has;
            _selectNone.Enabled = has && sel.Count > 0;
            _openLocation.Enabled = has && sel.Count > 0;
            _recycle.Enabled = has && sel.Count > 0;
            _summary.Text = sel.Count == 0 ? "Select the folders to remove. Double-click a folder to open its location."
                : SizeFormat.Count(sel.Count, "folder", "folders") + " selected" + (sel.Sum(f => f.EmptySubfolders) > 0 ? " (" + SizeFormat.Count(sel.Sum(f => 1 + f.EmptySubfolders), "folder", "folders") + " counting those inside)." : ".");
        }

        private void OpenLocation()
        {
            if (_sample) return;
            var f = SelectedFolders().FirstOrDefault();
            if (f == null) return;
            try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + f.FullPath + "\"") { UseShellExecute = true }); }
            catch (Win32Exception) { _status.Show(StatusKind.Warning, "File Explorer could not be opened."); _status.Visible = true; }
        }

        private void RecycleSelected()
        {
            if (_busy || _result == null) return;
            var folders = SelectedFolders();
            if (folders.Count == 0) return;
            var question = "Move " + SizeFormat.Count(folders.Count, "empty folder", "empty folders") + " (with the empty folders inside them) to the Recycle Bin?\n\n" +
                           "Each folder is checked again first, and skipped if something has been put into it. You can restore folders from the Recycle Bin.";
            if (MessageBox.Show(this, question, "Move to Recycle Bin", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            if (_sample) return;

            var root = _root;
            var ignore = _ignoreJunk;
            _cts = new CancellationTokenSource();
            var cts = _cts;
            SetBusy(true);
            UseWaitCursor = true;
            _status.Show(StatusKind.Progress, "Checking and moving folders...", "You can cancel. Folders already moved stay in the Recycle Bin.");
            _status.Visible = true;
            Task.Run(() => SafeRemover.Remove(root, folders, ignore, RecycleBin.Send, cts.Token)).ContinueWith(t =>
            {
                try { BeginInvoke((Action)(() => RecycleFinished(t, cts))); } catch (InvalidOperationException) { }
            });
        }

        private void RecycleFinished(Task<RemoveReport> t, CancellationTokenSource cts)
        {
            cts.Dispose();
            SetBusy(false);
            if (t.IsFaulted || t.IsCanceled)
            {
                _status.Show(StatusKind.Warning, "Stopped before everything was moved.", "Search again to see what is left.");
                _result = null;
                _list.Items.Clear();
                UpdateButtons();
                return;
            }
            var r = t.Result;
            var gone = new HashSet<string>(r.RemovedPaths, StringComparer.OrdinalIgnoreCase);
            _result.Folders.RemoveAll(f => gone.Contains(f.FullPath));
            ShowResult();
            var skipped = new List<string>();
            if (r.NoLongerEmpty > 0) skipped.Add(r.NoLongerEmpty + " no longer empty");
            if (r.Missing > 0) skipped.Add(r.Missing + " missing");
            if (r.Skipped > 0) skipped.Add(r.Skipped + " outside the chosen folder");
            if (r.Failed > 0) skipped.Add(r.Failed + " could not be moved");
            _status.Show(r.NotRemoved == 0 ? StatusKind.Success : StatusKind.Warning,
                "Moved " + SizeFormat.Count(r.Removed, "folder", "folders") + " (" + SizeFormat.Count(r.RemovedTotal, "folder", "folders") + " counting those inside) to the Recycle Bin.",
                r.NotRemoved == 0 ? "You can restore them from the Recycle Bin." : "Skipped: " + string.Join(", ", skipped) + ". Search again to refresh the list.");
            _status.Visible = true;
        }
    }
}
