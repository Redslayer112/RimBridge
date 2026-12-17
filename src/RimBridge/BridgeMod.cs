using System;
using System.IO;
using RimBridge.Core;
using UnityEngine;
using Verse;

namespace RimBridge
{
    /// <summary>Entry point: loads config, starts the read-only HTTP server. No Harmony needed.</summary>
    public class BridgeMod : Mod
    {
        public static SnapshotStore Store = new SnapshotStore();
        public static EventBuffer Events = new EventBuffer(500);
        public static BridgeServer Server;
        public static SnapshotExporter Exporter;
        public static PerfStats Perf = new PerfStats();
        public static string Token;
        public static BridgeSettings Settings;
        public static string ConfigDir;
        private static bool filesDeleted;

        public BridgeMod(ModContentPack content) : base(content)
        {
            try
            {
                Settings = GetSettings<BridgeSettings>();
                string dir = Path.Combine(GenFilePaths.ConfigFolderPath, "RimBridge");
                ConfigDir = dir;
                Directory.CreateDirectory(dir);
                FilePerms.RestrictToOwner(dir, true);        // token folder: owner only

                string tokenFile = Path.Combine(dir, "token.txt");
                if (File.Exists(tokenFile)) Token = File.ReadAllText(tokenFile).Trim();
                if (string.IsNullOrEmpty(Token))
                {
                    Token = Auth.GenerateToken();
                    FilePerms.WriteSecret(tokenFile, Token);
                }
                FilePerms.RestrictToOwner(tokenFile, false);   // fix files created by older versions too

                int port = 8765;
                string portFile = Path.Combine(dir, "port.txt");
                if (File.Exists(portFile)) int.TryParse(File.ReadAllText(portFile).Trim(), out port);
                string env = Environment.GetEnvironmentVariable("RIMBRIDGE_PORT");
                if (!string.IsNullOrEmpty(env)) int.TryParse(env, out port);

                ServerBackend backend = ServerBackend.Auto;
                string be = (Environment.GetEnvironmentVariable("RIMBRIDGE_SERVER") ?? "").Trim().ToLowerInvariant();
                if (be == "tcp") backend = ServerBackend.Tcp; else if (be == "httplistener") backend = ServerBackend.HttpListener;

                // The configured port first; if another program or game instance holds it, the next free one (up to 10 tries).
                Server = PortSearch.StartOnFirstFreePort(p =>
                {
                    var s = new BridgeServer(Store, Events, Token, p, m => Log.Message("[RimBridge Live] " + m), () => Current.ProgramState == ProgramState.Playing) { Backend = backend };
                    s.Perf = Perf;
                    return s;
                }, port, 10, m => Log.Message("[RimBridge Live] " + m));
                if (Server != null)
                {
                    // Runtime state, separate from port.txt (which is user input): where clients find this instance.
                    string activeFile = Path.Combine(dir, "active_port.txt");
                    File.WriteAllText(activeFile, Server.Port.ToString());
                    FilePerms.RestrictToOwner(activeFile, false);
                    AppDomain.CurrentDomain.ProcessExit += (s, e) => { try { File.Delete(activeFile); } catch { } };
                    Log.Message("[RimBridge Live] v" + BridgeServer.ModVersion + " ready on 127.0.0.1:" + Server.Port + " (" + Server.BackendName + "); token file: " + tokenFile);
                }
                else Log.Error("[RimBridge Live] no free port in " + port + ".." + (port + 9) + "; the bridge is disabled");

                string exportDir = ExportFolder(dir);
                Exporter = new SnapshotExporter(Store, Events, () => Current.ProgramState == ProgramState.Playing,
                    () => Settings.exportFiles, exportDir, BridgeServer.ModVersion, s => Log.Message("[RimBridge Live] " + s), Perf);
                Exporter.Start();
                TestHooks.AutoLoad();
            }
            catch (Exception ex)
            {
                Log.Error("[RimBridge Live] startup failed, bridge disabled: " + ex);
            }
        }

        /// <summary>RIMBRIDGE_EXPORT_DIR, else export_dir.txt, else a private per-user temp folder (XDG_RUNTIME_DIR when available).</summary>
        private static string ExportFolder(string configDir)
        {
            string env = Environment.GetEnvironmentVariable("RIMBRIDGE_EXPORT_DIR");
            if (!string.IsNullOrEmpty(env)) return env;
            string f = Path.Combine(configDir, "export_dir.txt");
            if (File.Exists(f)) { string t = File.ReadAllText(f).Trim(); if (t.Length > 0) return t; }
            string run = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            if (!string.IsNullOrEmpty(run) && Directory.Exists(run)) return Path.Combine(run, "rimbridge");
            return Path.Combine(Path.GetTempPath(), "rimbridge-" + Environment.UserName);
        }

        /// <summary>
        /// Deletes every file RimBridge wrote (snapshot files, token, port and export-folder files) and stops the bridge.
        /// The snapshot export is switched off so nothing is written again; a new token is created at the next game start.
        /// </summary>
        public static void DeleteAllFiles()
        {
            try
            {
                string exportDir = Exporter != null ? Exporter.Directory : null;
                if (Exporter != null) { Exporter.Stop(); Exporter.DeleteAll(); }
                if (Server != null) Server.Stop();
                var result = FileCleaner.Clean(ConfigDir, exportDir);
                Settings.exportFiles = false;
                LoadedModManager.GetMod<BridgeMod>().WriteSettings();
                filesDeleted = true;
                Log.Message("[RimBridge Live] deleted " + result.Deleted.Count + " items" + (result.Failed.Count > 0 ? ", could not delete " + result.Failed.Count : "") + "; bridge stopped");
            }
            catch (Exception ex) { Log.Error("[RimBridge Live] delete failed: " + ex); }
        }

        public static void ConfirmDeleteAll()
        {
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                "This deletes all files created by RimBridge (snapshot files, token, port and folder settings) and stops the bridge until the next game start.",
                DeleteAllFiles, true));
        }

        public override string SettingsCategory() { return "RimBridge"; }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var l = new Listing_Standard();
            l.Begin(inRect);
            l.Label("RimBridge shares live game state with local programs that hold the token (127.0.0.1 only, read-only).");
            l.GapLine();
            l.Label("FAIR MODE is ON by default: only what the player can see in the game is reported (unfogged map cells, the world map, offered quests). Future events (queued incidents, storyteller points) and fogged or hidden things are never reported.");
            l.Gap();
            bool off = Settings.revealAll;
            l.CheckboxLabeled("Turn off fair mode (reveals the whole map)", ref off);
            Settings.revealAll = off;
            if (off)
            {
                GUI.color = new Color(1f, 0.55f, 0.2f);
                l.Label("WARNING: fair mode is OFF. Unexplored and fogged information is exposed to any program holding the token. "
                      + "This can spoil the game and lets an AI agent see things the colonists do not know. Enable fair mode to restore fair play.");
                GUI.color = Color.white;
            }
            l.GapLine();
            l.Label("When the game window loses focus, Unity pauses the whole game loop, so the bridge can only serve the last state (flagged stale).");
            bool keep = Settings.keepRunningInBackground;
            l.CheckboxLabeled("Keep the game running while unfocused (keeps AI agents live)", ref keep);
            if (keep != Settings.keepRunningInBackground)
            {
                Settings.keepRunningInBackground = keep;
                // Session-only: touches Unity's flag, never the saved game preferences.
                UnityEngine.Application.runInBackground = keep || Prefs.RunInBackground;
            }
            l.Label("Same effect as Options > Run in background, but only while this is ticked. Uses CPU in the background.");
            l.GapLine();
            bool exp = Settings.exportFiles;
            l.CheckboxLabeled("Write snapshot files (health.md, colonists.md, ...) for local AI tools", ref exp);
            Settings.exportFiles = exp;
            l.Label("Folder (owner-only, deleted when the game closes): " + (Exporter != null ? Exporter.Directory : "n/a"));
            l.GapLine();
            l.Label(Server != null && Server.Running
                ? "Listening on 127.0.0.1:" + Server.Port + " (" + Server.BackendName + " server). Capture pauses on its own while no program asks for data."
                : "The bridge is not running (files deleted, or no free port).");
            l.GapLine();
            if (filesDeleted)
            {
                GUI.color = new Color(0.55f, 0.85f, 0.55f);
                l.Label("All RimBridge files are deleted and the bridge is stopped. A new token is created at the next game start.");
                GUI.color = Color.white;
            }
            else if (l.ButtonText("Delete all RimBridge files")) ConfirmDeleteAll();
            l.End();
        }
    }
}
