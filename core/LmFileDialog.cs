using System;
using UnityFileDialog;

namespace Litematica
{
    /// <summary>
    /// File dialogs backed by the game's own cross-platform FileBrowser
    /// (the same dialogs the editor uses for opening/saving levels).
    /// Returns null when cancelled or unavailable.
    /// </summary>
    internal static class LmFileDialog
    {
        public static string? ShowOpenFileDialog(string title, string description, string extension, string initialDirectory)
        {
            try
            {
                return FileBrowser.PickFile(initialDirectory, description, new[] { extension }, title);
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[FileDialog] open failed: {error.Message}");
                return null;
            }
        }

        public static string? ShowSaveFileDialog(string title, string description, string extension, string initialDirectory, string defaultFileName)
        {
            try
            {
                return FileBrowser.SaveFile(initialDirectory, defaultFileName, description, new[] { extension }, title);
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[FileDialog] save failed: {error.Message}");
                return null;
            }
        }
    }
}
