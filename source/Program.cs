using System;
using EmptyFolderFinder.UI;
using WUH.Shared;

namespace EmptyFolderFinder
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args) => UtilityForm.RunApp("Empty Folder Finder", () => new MainForm(args));
    }
}
