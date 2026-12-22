# Empty Folder Finder: testing record

Only results that were actually observed are recorded here.

## Environment
| | |
|---|---|
| OS | Windows 11 Home 26H2 (build 26300) |
| Date | 2026-12-21 |
| Rights | Standard (not elevated) process |

## Automated tests
`cd tests; dotnet run -c Release -- --live`: 19 passed, 0 failed (18 without `--live`, plus 1 live).
- Folder guard: Windows drive root, Windows and below, Program Files (both), ProgramData refused; Temp and Documents allowed; empty, blank, null and invalid paths rejected; look-alike name allowed.
- Scanning (temp folders only): empty branch listed once at its top with the inside count; a file deep inside makes every parent not empty while empty siblings are still listed; the chosen folder is never listed; zero-byte and hidden files count as files; desktop.ini / Thumbs.db / .DS_Store off by default and on with the option; junctions (and a loop back to the root) not followed, counted, and make their folder not empty; a folder with list access denied is counted as unreadable and not listed; missing folder, cancellation, progress counter; non-ASCII names.
- Safe removal (with a stand-in delete): moves only folders still empty; skips a folder something was put into, a vanished folder, a folder that gained a link; never touches the chosen folder, paths outside it (also `..` and look-alike names); a failing delete is counted and the rest continue; cancellation; junk option re-checked with the same setting.
- Live: `RecycleBin.Send` through `SafeRemover` on one empty temp folder (with an empty folder inside): it left its parent. This leaves one empty dummy folder in the real Recycle Bin.

## Manual checks
- [x] Sample data renders in light and dark mode without clipped text or a horizontal scrollbar (2026-12-21).
- [x] Release exe starts and shows the "Empty Folder Finder" window (screenshots taken from it) (2026-12-21).
- [x] Release exe: 75776 bytes, Microsoft Defender found no threats.

## Not tested
- [ ] Clicking through the real window: Find empty folders, Cancel, the confirmation dialog and Move selected to Recycle Bin were exercised through the Core functions only. (The `Choose folder` dialog was not opened.)
- [ ] Open folder location (File Explorer launch).
- [ ] Recycle Bin behaviour on network drives, removable drives and OneDrive-synced folders; very long paths (over 260 characters).
- [ ] Large folder trees (hundreds of thousands of folders) for speed and memory.
- [ ] Cloud placeholder folders (treated as links by design, not tried).
- [ ] Windows 10. High DPI (150 % and above). Keyboard-only use.
