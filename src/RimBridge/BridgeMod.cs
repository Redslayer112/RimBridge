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

        public BridgeMod(ModContentPack content) : base(content)
        {
            try
            {
                Settings = GetSettings<BridgeSettings>();
                string dir = Path.Combine(GenFilePaths.ConfigFolderPath, "RimBridge");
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

                Server = new BridgeServer(Store, Events, Token, port, s => Log.Message("[RimBridge] " + s),
                    () => Current.ProgramState == ProgramState.Playing);
                Server.Perf = Perf;
                if (Server.Start())
                    Log.Message("[RimBridge] v" + BridgeServer.ModVersion + " ready; token file: " + tokenFile);

                string exportDir = ExportFolder(dir);
                Exporter = new SnapshotExporter(Store, Events, () => Current.ProgramState == ProgramState.Playing,
                    () => Settings.exportFiles, exportDir, BridgeServer.ModVersion, s => Log.Message("[RimBridge] " + s), Perf);
                Exporter.Start();
                TestHooks.AutoLoad();
            }
            catch (Exception ex)
            {
                Log.Error("[RimBridge] startup failed, bridge disabled: " + ex);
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

        public override string SettingsCategory() { return "RimBridge"; }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var l = new Listing_Standard();
            l.Begin(inRect);
            l.Label("RimBridge shares live game state with local programs that have your token (127.0.0.1 only, read-only).");
            l.GapLine();
            l.Label("FAIR MODE is ON by default: only what you can see in the game is reported: unfogged map cells, the world map, offered quests. Never future events (queued incidents, storyteller points), fogged or hidden things.");
            l.Gap();
            bool off = Settings.revealAll;
            l.CheckboxLabeled("Turn OFF fair mode (reveal the whole map)", ref off);
            Settings.revealAll = off;
            if (off)
            {
                GUI.color = new Color(1f, 0.55f, 0.2f);
                l.Label("WARNING: fair mode is OFF. Unexplored/fogged information is now exposed to anything holding your token. "
                      + "This can spoil the game for you and lets an AI helper see things your colonists do not know. Turn it back on to play fair.");
                GUI.color = Color.white;
            }
            l.GapLine();
            l.Label("When the game window loses focus, Unity pauses the whole game loop, so the bridge can only serve the last state (flagged stale).");
            bool keep = Settings.keepRunningInBackground;
            l.CheckboxLabeled("Keep the game running while unfocused (so AI helpers stay live)", ref keep);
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
            l.End();
        }
    }
}
