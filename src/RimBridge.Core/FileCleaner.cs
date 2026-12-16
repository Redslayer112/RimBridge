using System;
using System.Collections.Generic;
using System.IO;

namespace RimBridge.Core
{
    /// <summary>
    /// Deletes every file RimBridge creates outside the game's own folders: the snapshot files in the export folder and the
    /// token/port/export-folder files in the config folder. Only files with RimBridge's own names are removed; a folder is
    /// removed only when it is empty afterwards.
    /// </summary>
    public static class FileCleaner
    {
        public static readonly string[] ConfigFiles = { "token.txt", "port.txt", "active_port.txt", "export_dir.txt" };

        public sealed class Result
        {
            public readonly List<string> Deleted = new List<string>();
            public readonly List<string> Failed = new List<string>();
        }

        public static Result Clean(string configDir, string exportDir)
        {
            var r = new Result();
            if (!string.IsNullOrEmpty(exportDir) && Directory.Exists(exportDir))
            {
                var names = new List<string>(BridgeServer.SectionOrder) { "health", "events" };
                foreach (string n in names) { Delete(Path.Combine(exportDir, n + ".md"), r); Delete(Path.Combine(exportDir, n + ".md.tmp"), r); }
                RemoveIfEmpty(exportDir, r);
            }
            if (!string.IsNullOrEmpty(configDir) && Directory.Exists(configDir))
            {
                foreach (string f in ConfigFiles) Delete(Path.Combine(configDir, f), r);
                RemoveIfEmpty(configDir, r);
            }
            return r;
        }

        private static void Delete(string path, Result r)
        {
            try { if (File.Exists(path)) { File.Delete(path); r.Deleted.Add(path); } }
            catch { r.Failed.Add(path); }
        }

        private static void RemoveIfEmpty(string dir, Result r)
        {
            try
            {
                if (Directory.GetFileSystemEntries(dir).Length == 0) { Directory.Delete(dir); r.Deleted.Add(dir); }
            }
            catch { r.Failed.Add(dir); }
        }
    }
}
