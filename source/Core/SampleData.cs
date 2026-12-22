using System;

namespace EmptyFolderFinder.Core
{
    /// <summary>Made-up results for screenshots (WUH_SAMPLE=1), so a real PC's folders are never shown.</summary>
    public static class SampleData
    {
        public static ScanResult Result()
        {
            EmptyFolder F(string rel, int subs, int y, int m, int d) =>
                new EmptyFolder { FullPath = @"C:\Sample\" + rel, RelativePath = rel, EmptySubfolders = subs, ModifiedUtc = new DateTime(y, m, d, 10, 30, 0, DateTimeKind.Utc) };
            var r = new ScanResult { FoldersChecked = 482, Unreadable = 1, LinksSkipped = 1 };
            r.Folders.Add(F(@"Backup\Old photos\2019", 3, 2024, 2, 11));
            r.Folders.Add(F(@"Documents\Archive\Taxes 2018", 0, 2023, 4, 2));
            r.Folders.Add(F(@"Downloads\Setup files (extracted)", 4, 2025, 9, 18));
            r.Folders.Add(F(@"Music\Unknown Artist", 1, 2022, 11, 30));
            r.Folders.Add(F(@"Projects\Website\old-build", 2, 2026, 1, 7));
            r.Folders.Add(F(@"Videos\Exports", 0, 2025, 6, 24));
            r.Folders.Add(F(@"Work\Drafts\Empty template", 0, 2026, 3, 15));
            return r;
        }
    }
}
