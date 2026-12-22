using System.IO;
using System.Text;

namespace ValheimHCMod.Core
{
    internal static class AtomicFile
    {
        /// <summary>A crash halfway leaves the old file intact: losing a ledger would lock out or let in everyone.</summary>
        public static void WriteAllText(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, text, Encoding.UTF8);

            if (File.Exists(path))
            {
                File.Replace(tempPath, path, null);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }
    }
}
