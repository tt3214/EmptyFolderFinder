using Microsoft.VisualBasic.FileIO;

namespace EmptyFolderFinder.Sys
{
    /// <summary>Moves a folder to the Recycle Bin. There is no permanent-delete path in this app.</summary>
    public static class RecycleBin
    {
        public static void Send(string path) =>
            FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
    }
}
