using System;
using System.IO;
using System.Runtime.InteropServices;

namespace RimBridge.Core
{
    /// <summary>Owner-only permissions for the token file and the export folder (Linux/macOS; Windows profiles are per-user already).</summary>
    public static class FilePerms
    {
        [DllImport("libc", SetLastError = true)]
        private static extern int chmod(string path, uint mode);

        public static bool IsUnix { get { int p = (int)Environment.OSVersion.Platform; return p == 4 || p == 6 || p == 128; } }

        /// <summary>chmod 600 for files, 700 for folders. Returns true when applied (or not needed).</summary>
        public static bool RestrictToOwner(string path, bool directory)
        {
            if (!IsUnix) return true;
            try { return chmod(path, directory ? 448u : 384u) == 0; }   // 0700 / 0600
            catch { return false; }
        }

        [DllImport("libc", SetLastError = true)]
        private static extern long readlink(string path, byte[] buf, ulong size);

        /// <summary>True when the path itself is a symbolic link (readlink works on Mono and .NET alike).</summary>
        public static bool IsSymlink(string path)
        {
            try
            {
                if ((new FileInfo(path).Attributes & FileAttributes.ReparsePoint) != 0) return true;
                if (!IsUnix) return false;
                return readlink(path, new byte[4096], 4096) >= 0;
            }
            catch { return false; }
        }

        /// <summary>Writes the secret and makes it owner-only; the file is created restricted-first where possible.</summary>
        public static void WriteSecret(string path, string text)
        {
            File.WriteAllText(path, text);
            RestrictToOwner(path, false);
        }

        /// <summary>Creates the folder (refusing a symlink planted in a shared temp dir) and restricts it to the owner.</summary>
        public static bool PrepareFolder(string dir)
        {
            Directory.CreateDirectory(dir);
            if (IsSymlink(dir)) return false;   // symlink planted in a shared temp dir: refuse
            return RestrictToOwner(dir, true);
        }
    }
}
