#if RIMBRIDGE_TESTHOOKS
using System;
using System.Linq;
using RimWorld;
using Verse;

namespace RimBridge
{
    /// <summary>
    /// TEST-ONLY. Inactive unless env RIMBRIDGE_TEST=1 is set when the game starts.
    /// Uses the game's own quest generator so quest output can be verified without a GUI.
    /// Never exposed over HTTP; the bridge itself remains read-only.
    /// </summary>
    public static class TestHooks
    {
        private static bool done;

        /// <summary>
        /// TEST-ONLY. With RIMBRIDGE_AUTOLOAD=<save name>, loads that save from the scratch profile once the game has started,
        /// so the tester does not have to click through the menu. Refuses unless the save-data folder is the scratch folder.
        /// </summary>
        public static void AutoLoad()
        {
            string name = Environment.GetEnvironmentVariable("RIMBRIDGE_AUTOLOAD");
            string scratch = Environment.GetEnvironmentVariable("RIMBRIDGE_SCRATCH");
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(scratch)) return;
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                try
                {
                    string folder = GenFilePaths.SaveDataFolderPath;
                    if (folder == null || !folder.Replace('\\', '/').StartsWith(scratch.TrimEnd('/') + "/"))
                    { Log.Warning("[RimBridge Live][test] autoload refused: not the scratch folder"); return; }
                    if (!System.IO.File.Exists(GenFilePaths.FilePathForSavedGame(name))) { Log.Warning("[RimBridge Live][test] autoload: no such save " + name); return; }
                    Log.Message("[RimBridge Live][test] autoloading " + name);
                    GameDataSaveLoader.LoadGame(name);
                }
                catch (Exception ex) { Log.Error("[RimBridge Live][test] autoload: " + ex); }
            });
        }

        private static float shotsStart = -1f;
        private static int shotStep;

        /// <summary>
        /// TEST-ONLY (promo video). With RIMBRIDGE_SHOTS=&lt;folder&gt; and the scratch-folder guard, takes real screenshots of the running game
        /// (colony view, trade window, the mod's settings window) at fixed real-time offsets after the enrich step. The player faction is
        /// renamed in memory only ("Demo Colony") so no personal colony name appears.
        /// </summary>
        private static void ShotsTick()
        {
            string dir = Environment.GetEnvironmentVariable("RIMBRIDGE_SHOTS");
            string scratch = Environment.GetEnvironmentVariable("RIMBRIDGE_SCRATCH");
            if (shotsStart < 0f || string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(scratch) || shotStep >= 21) return;
            string folder = GenFilePaths.SaveDataFolderPath;
            if (folder == null || !folder.Replace('\\', '/').StartsWith(scratch.TrimEnd('/') + "/")) return;
            float t = UnityEngine.Time.realtimeSinceStartup - shotsStart;
            Map map = Find.AnyPlayerHomeMap ?? Find.CurrentMap;
            if (map == null) return;
            Pawn anchor = map.mapPawns.FreeColonistsSpawned.FirstOrDefault();
            Action<string> shot = name => { System.IO.Directory.CreateDirectory(dir); UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, name + ".png"), 2); Log.Message("[RimBridge Live][test] screenshot " + name); };
            try
            {
                switch (shotStep)
                {
                    case 0: if (t < 6f) return; Faction.OfPlayer.Name = "Demo Colony"; Find.WindowStack.TryRemove(typeof(Dialog_Trade), false); if (anchor != null) Find.CameraDriver.JumpToCurrentMapLoc(anchor.Position); shotStep++; return;
                    case 1: if (t < 9f) return; shot("colony"); shotStep++; return;
                    case 2: if (t < 10.5f) return; Find.CameraDriver.SetRootSize(34f); shotStep++; return;
                    case 3: if (t < 12.5f) return; shot("colony_wide"); shotStep++; return;
                    case 4: if (t < 13.5f) return; Find.CameraDriver.SetRootSize(20f); shotStep++; return;
                    case 5:
                        if (t < 14.5f) return;
                        { TradeShip ship = map.passingShipManager.passingShips.OfType<TradeShip>().FirstOrDefault(); if (ship != null && anchor != null) Find.WindowStack.Add(new Dialog_Trade(anchor, ship)); }
                        shotStep++; return;
                    case 6: if (t < 17f) return; shot("trade"); shotStep++; return;
                    case 7: if (t < 18f) return; Find.WindowStack.TryRemove(typeof(Dialog_Trade), false); shotStep++; return;
                    case 8: if (t < 19f) return; Find.WindowStack.Add(new Dialog_ModSettings(LoadedModManager.GetMod<BridgeMod>())); shotStep++; return;
                    case 9: if (t < 21.5f) return; shot("settings"); shotStep++; return;
                    case 10: if (t < 22.5f) return; Find.WindowStack.TryRemove(typeof(Dialog_ModSettings), false); shotStep++; return;
                    case 11: if (t < 24f) return; BridgeMod.ConfirmDeleteAll(); shotStep++; return;
                    case 12: if (t < 26.5f) return; shot("confirm"); shotStep++; return;          // captured one frame before the deletion
                    case 13:
                        if (t < 27.5f) return;
                        Find.WindowStack.TryRemove(typeof(Dialog_MessageBox), false);
                        if (Environment.GetEnvironmentVariable("RIMBRIDGE_CLEAN_TEST") == "1") BridgeMod.DeleteAllFiles();   // same call the confirmation button makes
                        Find.WindowStack.Add(new Dialog_ModSettings(LoadedModManager.GetMod<BridgeMod>())); shotStep++; return;
                    case 14: if (t < 30f) return; shot("settings_deleted"); shotStep++; return;
                    case 15:
                        if (t < 31f) return;
                        Find.WindowStack.TryRemove(typeof(Dialog_ModSettings), false);
                        if (Environment.GetEnvironmentVariable("RIMBRIDGE_TABS") == "1") Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Schedule"), false);
                        shotStep++; return;
                    case 16: if (t < 33f) return; if (Environment.GetEnvironmentVariable("RIMBRIDGE_TABS") == "1") shot("tab_schedule"); shotStep++; return;       // captured one frame before the next switch
                    case 17: if (t < 34f) return; if (Environment.GetEnvironmentVariable("RIMBRIDGE_TABS") == "1") Find.MainTabsRoot.SetCurrentTab(DefDatabase<MainButtonDef>.GetNamed("Work"), false); shotStep++; return;
                    case 18: if (t < 36f) return; if (Environment.GetEnvironmentVariable("RIMBRIDGE_TABS") == "1") shot("tab_work"); shotStep++; return;
                    case 19: if (t < 37f) return; if (Environment.GetEnvironmentVariable("RIMBRIDGE_TABS") == "1") Find.MainTabsRoot.EscapeCurrentTab(false); shotStep++; return;
                    case 20: if (t < 38f) return; Log.Message("[RimBridge Live][test] screenshots done"); shotStep = 99; return;
                }
            }
            catch (Exception ex) { Log.Error("[RimBridge Live][test] shots: " + ex); shotStep = 99; }
        }

        public static void Tick()
        {
            ShotsTick();
            string mode = Environment.GetEnvironmentVariable("RIMBRIDGE_TEST");
            if (done || (mode != "1" && mode != "enrich")) return;
            if (Find.TickManager.TicksGame < (mode == "enrich" ? 1 : 300)) return;
            done = true;
            if (mode == "enrich") { Enrich(); shotsStart = UnityEngine.Time.realtimeSinceStartup; return; }
            // Safety: only ever act on a brand-new throwaway colony, never a loaded older save.
            if (Find.TickManager.TicksGame > 20000) { Log.Warning("[RimBridge Live][test] refusing: not a fresh colony"); return; }
            try { BuildScenario(); } catch (Exception ex) { Log.Error("[RimBridge Live][test] scenario: " + ex); }
            try
            {
                Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
                int made = 0, withChoice = 0;
                foreach (QuestScriptDef root in DefDatabase<QuestScriptDef>.AllDefsListForReading.Where(d => d.IsRootRandomSelected).InRandomOrder())
                {
                    if (made >= 14 || withChoice >= 3) break;
                    try
                    {
                        Quest q = QuestUtility.GenerateQuestAndMakeAvailable(root, 400f);
                        if (q == null) continue;
                        made++;
                        if (q.PartsListForReading.Any(p => p is QuestPart_Choice c && c.choices.Count >= 2)) withChoice++;
                    }
                    catch (Exception) { }
                }
                Log.Message("[RimBridge Live][test] generated " + made + " quests, " + withChoice + " with multiple reward choices");
            }
            catch (Exception ex) { Log.Error("[RimBridge Live][test] " + ex); }
        }

        /// <summary>
        /// TEST-ONLY. Makes a LOADED COPY of a save more interesting (extra colonists, injuries, mood thoughts, a trader, a small raid).
        /// Refuses unless the save-data folder is the throwaway scratch folder named in RIMBRIDGE_SCRATCH, so it can never touch real saves.
        /// </summary>
        private static void Enrich()
        {
            string scratch = Environment.GetEnvironmentVariable("RIMBRIDGE_SCRATCH");
            string folder = GenFilePaths.SaveDataFolderPath;
            if (string.IsNullOrEmpty(scratch) || folder == null || !folder.Replace('\\', '/').StartsWith(scratch.TrimEnd('/') + "/"))
            { Log.Warning("[RimBridge Live][test] enrich refused: save data folder is not the scratch folder (" + folder + ")"); return; }
            Map map = Find.AnyPlayerHomeMap ?? Find.CurrentMap;
            if (map == null) return;
            Pawn anchor = map.mapPawns.FreeColonistsSpawned.FirstOrDefault();
            if (anchor == null) return;
            var added = new System.Collections.Generic.List<Pawn>();
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true));
                    GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(anchor.Position, map, 8), map);
                    added.Add(p);
                }
            }
            catch (Exception ex) { Log.Error("[RimBridge Live][test] colonists: " + ex); }
            try
            {
                // one slave, so the capture contains all three kinds of people
                Pawn slave = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Slave, Faction.OfPlayer, forceGenerateNewPawn: true));
                GenSpawn.Spawn(slave, CellFinder.RandomClosewalkCellNear(anchor.Position, map, 8), map);
                slave.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Slave);
                Log.Message("[RimBridge Live][test] slave added: " + slave.LabelShort + " isSlaveOfColony=" + slave.IsSlaveOfColony);
            }
            catch (Exception ex) { Log.Error("[RimBridge Live][test] slave: " + ex); }
            try
            {
                for (int i = 0; i < added.Count; i++)
                {
                    Pawn p = added[i];
                    if (i % 3 == 0) p.TakeDamage(new DamageInfo(DamageDefOf.Cut, 9f, 0f, -1f, null, p.health.hediffSet.GetRandomNotMissingPart(DamageDefOf.Cut)));
                    foreach (string t in new[] { "AteLavishMeal", "SleptOutside", "SleptInCold", "AteWithoutTable", "ObservedLayingCorpse" })
                    {
                        ThoughtDef d = DefDatabase<ThoughtDef>.GetNamed(t, false);
                        if (d != null && Rand.Bool && p.needs != null && p.needs.mood != null) p.needs.mood.thoughts.memories.TryGainMemory(d);
                    }
                }
            }
            catch (Exception ex) { Log.Error("[RimBridge Live][test] hediffs/thoughts: " + ex); }
            try
            {
                IncidentParms tp = StorytellerUtility.DefaultParmsNow(IncidentDefOf.OrbitalTraderArrival.category, map);
                IncidentDefOf.OrbitalTraderArrival.Worker.TryExecute(tp);
                TradeShip ship = map.passingShipManager.passingShips.OfType<TradeShip>().FirstOrDefault();
                if (ship != null) Find.WindowStack.Add(new Dialog_Trade(anchor, ship));
            }
            catch (Exception ex) { Log.Error("[RimBridge Live][test] trader: " + ex); }
            try
            {
                // Fair-mode filter check: distinctive wild animals in FOGGED cells (must be hidden while fair mode is on)
                // and in plain view (must always show).
                var fogged = map.AllCells.Where(c => c.Fogged(map) && c.Standable(map)).InRandomOrder().Take(40).ToList();
                int hid = 0, shown = 0;
                foreach (var spec in new[] { new { N = "Elephant", C = 4 }, new { N = "Cougar", C = 3 } })
                {
                    PawnKindDef k = DefDatabase<PawnKindDef>.GetNamed(spec.N, false);
                    for (int i = 0; k != null && i < spec.C && fogged.Count > 0; i++)
                    { GenSpawn.Spawn(PawnGenerator.GeneratePawn(k, null), fogged[(hid * 5) % fogged.Count], map); hid++; }
                }
                PawnKindDef vis = DefDatabase<PawnKindDef>.GetNamed("Rhinoceros", false);
                for (int i = 0; vis != null && i < 3; i++)
                { GenSpawn.Spawn(PawnGenerator.GeneratePawn(vis, null), CellFinder.RandomClosewalkCellNear(anchor.Position, map, 10), map); shown++; }
                Log.Message("[RimBridge Live][test] wild animals: " + hid + " spawned in fog (Elephant x4, Cougar x3 expected), " + shown + " in view (Rhinoceros x3); fogged standable cells found: " + fogged.Count);
            }
            catch (Exception ex) { Log.Error("[RimBridge Live][test] animals: " + ex); }
            try
            {
                IncidentParms rp = StorytellerUtility.DefaultParmsNow(IncidentDefOf.RaidEnemy.category, map);
                rp.points = 150f;
                IncidentDefOf.RaidEnemy.Worker.TryExecute(rp);
            }
            catch (Exception ex) { Log.Error("[RimBridge Live][test] raid: " + ex); }
            Log.Message("[RimBridge Live][test] enriched loaded copy: +" + added.Count + " colonists, trader, small raid");
        }

        private static bool Clear(Map map, IntVec3 c)
        {
            return c.InBounds(map) && !c.Roofed(map) && c.GetEdifice(map) == null && c.GetFirstThing<Pawn>(map) == null
                && !c.GetTerrain(map).IsWater && c.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Light);
        }

        private static IntVec3 FindRect(Map map, IntVec3 origin, int w, int h)
        {
            for (int r = 3; r < 40; r++)
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                    {
                        IntVec3 o = new IntVec3(origin.x + dx, 0, origin.z + dz);
                        bool ok = true;
                        for (int x = 0; x < w && ok; x++) for (int z = 0; z < h && ok; z++) ok = Clear(map, o + new IntVec3(x, 0, z));
                        if (ok)
                        {
                            // throwaway colony: clear any plants in the chosen rect
                            for (int x = 0; x < w; x++) for (int z = 0; z < h; z++) { Plant pl = (o + new IntVec3(x, 0, z)).GetPlant(map); if (pl != null) pl.Destroy(); }
                            return o;
                        }
                    }
            return IntVec3.Invalid;
        }

        private static Thing Place(Map map, string defName, IntVec3 c)
        {
            ThingDef d = DefDatabase<ThingDef>.GetNamed(defName, false);
            if (d == null) return null;
            Thing t = ThingMaker.MakeThing(d, d.MadeFromStuff ? GenStuff.DefaultStuffFor(d) : null);
            t.SetFaction(Faction.OfPlayer);
            return GenSpawn.Spawn(t, c, map, Rot4.North);
        }

        /// <summary>Throwaway-colony only: power row (solar x2, wind, battery, lamp) + a rice field.</summary>
        private static void BuildScenario()
        {
            Map map = Find.CurrentMap;
            Pawn anchor = map.mapPawns.FreeColonistsSpawned.First();
            IntVec3 o = FindRect(map, anchor.Position, 14, 10);
            if (!o.IsValid) { Log.Warning("[RimBridge Live][test] no clear area"); return; }
            // conduit row at z+4, generators above (3x3 solar need space), battery/lamp below
            for (int x = 0; x < 14; x++) Place(map, "PowerConduit", o + new IntVec3(x, 0, 4));
            Place(map, "SolarGenerator", o + new IntVec3(2, 0, 7));   // 4x4: spans x0..3, z5..8
            Place(map, "SolarGenerator", o + new IntVec3(7, 0, 7));   // spans x5..8
            Place(map, "WindTurbine", o + new IntVec3(12, 0, 5));
            Place(map, "Battery", o + new IntVec3(2, 0, 3));
            Place(map, "StandingLamp", o + new IntVec3(6, 0, 3));
            Place(map, "StandingLamp", o + new IntVec3(9, 0, 3));
            // rice field
            IntVec3 f = FindRect(map, o + new IntVec3(0, 0, 11), 6, 4);
            if (f.IsValid)
            {
                var zone = new Zone_Growing(map.zoneManager);
                map.zoneManager.RegisterZone(zone);
                for (int x = 0; x < 6; x++) for (int z = 0; z < 4; z++) zone.AddCell(f + new IntVec3(x, 0, z));
                ThingDef rice = DefDatabase<ThingDef>.GetNamed("Plant_Rice", false);
                if (rice != null)
                {
                    zone.SetPlantDefToGrow(rice);
                    for (int i = 0; i < 5; i++)
                    {
                        var plant = ThingMaker.MakeThing(rice) as Plant;
                        if (plant == null) continue;
                        plant.Growth = 0.3f + 0.1f * i;
                        GenSpawn.Spawn(plant, f + new IntVec3(i, 0, 1), map);
                    }
                }
            }
            Log.Message("[RimBridge Live][test] scenario built at " + o);
        }
    }
}
#else
namespace RimBridge
{
    /// <summary>Release builds contain no test code. Build with scripts/build.sh --test-hooks to include it.</summary>
    public static class TestHooks { public static void Tick() { } public static void AutoLoad() { } }
}
#endif
