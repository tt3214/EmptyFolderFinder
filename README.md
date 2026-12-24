# Empty Folder Finder

Find empty folders inside a folder you choose, and move the ones you select to the Recycle Bin.
Part of Windows Utility Hub. One small `.exe`, no installer.

## Features
| Action | Notes |
|---|---|
| Choose folder | Refuses the top of the Windows drive, Windows, Program Files, Program Files (x86) and ProgramData (and everything below them). |
| Option | "Treat folders containing only desktop.ini / Thumbs.db / .DS_Store as empty" (off by default). |
| Find empty folders | A folder is empty when it has no files and all its sub-folders are empty. Progress and Cancel. |
| Results | Only the top-most empty folder of each empty branch, with the number of empty folders inside it, its path relative to the chosen folder and its modified date. |
| Select | Select all, Select none, or pick rows yourself. |
| Move to Recycle Bin | Confirmation first. Each folder is checked again right before it is moved (no files, no links) and skipped if that changed. Recycle Bin only. |
| Open folder location | Opens File Explorer with the folder selected (also on double-click). |

## How it works
- Core logic (`source/Core`) is plain .NET and unit tested. `Sys/RecycleBin.cs` is the only place that touches the Recycle Bin (`Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory` with `SendToRecycleBin`, part of .NET Framework).
- Junctions and symbolic links are never followed; a folder that contains one is not empty. Folders that cannot be read are counted, skipped and not treated as empty.
- The chosen folder itself is never listed or removed, even if it is entirely empty.

## Security
- Only local folder reads and Recycle Bin moves. No network requests, no telemetry, nothing stored.

## Build and test
```powershell
cd source; dotnet build -c Release            # bin\Release\net48\EmptyFolderFinder.exe
cd ..\tests; dotnet run -c Release            # unit and temp-folder tests
dotnet run -c Release -- --live               # also moves one empty temp folder to the real Recycle Bin
```
Tests only touch temp folders they create and delete.

## Screenshots
`WUH_SAMPLE=1` shows made-up folders so screenshots never reveal real folders.

## Download and verify
- Download `EmptyFolderFinder.exe` and `SHA256.txt` from the [latest release](https://github.com/tt3214/EmptyFolderFinder/releases/latest).
- Check the file before running it: `(Get-FileHash .\EmptyFolderFinder.exe -Algorithm SHA256).Hash` must equal the value in `SHA256.txt`.
- Or build it yourself from this source with the .NET SDK: `dotnet build source -c Release`, and run the tests with `dotnet run -c Release --project tests`.
- The exe is not code-signed yet, so Windows SmartScreen may warn on first run.

## Repository layout
- `source/`: the app. `tests/`: dependency-free test runner. `docs/`: testing notes. `assets/`: icon and screenshots.
- `shared/`: the window, theme and button code that every NeatExe tool compiles into its exe (an identical copy is in each tool's repository).

## More free Windows tools
Part of **[NeatExe](https://neatexe.com)**, a collection of free, portable Windows tools. See the [full list of tools](https://github.com/tt3214/windows-utility-hub), each open source with checksummed releases.

Tool page with download and checksum: https://neatexe.com/tools/empty-folder-finder

## Licence
[MIT](LICENSE).
