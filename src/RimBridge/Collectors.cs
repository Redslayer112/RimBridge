using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RimBridge.Core;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBridge
{
    /// <summary>Main-thread-only. Each method returns a serialized JSON fragment.</summary>
    public static partial class Collectors
    {
        private static readonly Regex Tags = new Regex("<.*?>", RegexOptions.Compiled);
        public static string Clean(string s) { return s == null ? null : Tags.Replace(s, "").Trim(); }

        private static string Pct(float f) { return Math.Round(f, 3).ToString(System.Globalization.CultureInfo.InvariantCulture); }

        // ---- colony ----------------------------------------------------------------
        public static string Colony(Map map)
        {
            var w = new JsonWriter().BeginObject();
            w.Prop("game_version", VersionControl.CurrentVersionString);
            w.Prop("tick", Find.TickManager.TicksGame);
            w.Prop("days_passed", GenDate.DaysPassed);
            w.Prop("paused", Find.TickManager.Paused);
            w.Prop("storyteller", Find.Storyteller != null && Find.Storyteller.def != null ? Find.Storyteller.def.defName : null);
            w.Prop("difficulty", Find.Storyteller != null && Find.Storyteller.difficultyDef != null ? Find.Storyteller.difficultyDef.defName : null);
            w.Name("dlc").BeginObject()
                .Prop("royalty", ModsConfig.RoyaltyActive).Prop("ideology", ModsConfig.IdeologyActive)
                .Prop("biotech", ModsConfig.BiotechActive).Prop("anomaly", ModsConfig.AnomalyActive)
                .Prop("odyssey", ModsConfig.OdysseyActive).EndObject();
            w.Name("active_mods").BeginArray();
            foreach (var m in LoadedModManager.RunningModsListForReading) w.Value(m.PackageId);
            w.EndArray();
            if (map != null)
            {
                w.Prop("population", map.mapPawns.FreeColonistsSpawned.Count(p => !p.IsSlaveOfColony));                 // free colonists only
                w.Prop("population_all_locations", PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.Count(p => !p.IsSlaveOfColony));
                w.Prop("slaves", SafeInt(() => map.mapPawns.SlavesOfColonySpawned.Count));        // population counts free colonists only
                w.Prop("prisoners", SafeInt(() => map.mapPawns.PrisonersOfColonySpawned.Count));
                w.Prop("wealth_total", Math.Round(map.wealthWatcher.WealthTotal));
                w.Prop("wealth_items", Math.Round(map.wealthWatcher.WealthItems));
                w.Prop("wealth_buildings", Math.Round(map.wealthWatcher.WealthBuildings));
                w.Prop("wealth_pawns", Math.Round(map.wealthWatcher.WealthPawns));
                // Storyteller internals are not shown to the player: only exposed when the player turned fair mode off.
                if (!Fair) w.Prop("threat_points_now", Math.Round(StorytellerUtility.DefaultThreatPointsNow(map)));
            }
            w.EndObject();
            return w.ToString();
        }

        // ---- colonists -------------------------------------------------------------
        /// <summary>Evaluates a game query that might throw on odd (modded) data; one failure must not drop the colonist.</summary>
        private static bool SafeBool(Func<bool> f) { try { return f(); } catch { return false; } }
        private static string SafeString(Func<string> f) { try { return f(); } catch { return null; } }

        /// <summary>One colonist as a JSON object (used per-frame by the time-sliced capture).</summary>
        public static void WriteColonist(JsonWriter w, Pawn p)
        {
            w.BeginObject();
            w.Prop("name", p.LabelShort);
            w.Prop("kind", p.IsPrisonerOfColony ? "prisoner" : p.IsSlaveOfColony ? "slave" : "colonist");
            if (p.IsPrisonerOfColony && p.guest != null)
                w.Name("prisoner").BeginObject().Prop("mode", p.guest.ExclusiveInteractionMode != null ? p.guest.ExclusiveInteractionMode.defName : null)
                 .Prop("resistance", Math.Round(p.guest.Resistance, 1)).EndObject();
            w.Prop("location", LocationOf(p));
            w.Prop("full_name", p.Name != null ? p.Name.ToStringFull : p.LabelShort);
            w.Prop("age", p.ageTracker.AgeBiologicalYears);
            w.Prop("health_pct", Math.Round(p.health.summaryHealth.SummaryHealthPercent, 3));
            w.Prop("downed", p.Downed);
            w.Prop("drafted", p.Drafted);
            w.Prop("mental_state", p.MentalState != null ? p.MentalState.def.defName : null);
            w.Prop("job", p.CurJob != null ? p.CurJob.def.defName : null);
            w.Prop("job_report", p.jobs != null && p.jobs.curDriver != null ? Clean(p.jobs.curDriver.GetReport()) : null);

            w.Name("capacities").BeginObject();
            foreach (PawnCapacityDef cap in DefDatabase<PawnCapacityDef>.AllDefsListForReading)
                if (cap.showOnHumanlikes && PawnCapacityUtility.BodyCanEverDoCapacity(p.RaceProps.body, cap))
                    w.Prop(cap.defName, Math.Round(p.health.capacities.GetLevel(cap), 2));
            w.EndObject();
            w.Prop("childhood", p.story != null && p.story.Childhood != null ? Clean(p.story.Childhood.TitleCapFor(p.gender)) : null);
            w.Prop("adulthood", p.story != null && p.story.Adulthood != null ? Clean(p.story.Adulthood.TitleCapFor(p.gender)) : null);
            w.Prop("incapable_of", p.story != null ? p.story.DisabledWorkTagsBackstoryAndTraits.ToString() : null);
            w.Prop("ideo", ModsConfig.IdeologyActive && p.Ideo != null ? Clean(p.Ideo.name) : null);
            w.Prop("title", ModsConfig.RoyaltyActive && p.royalty != null && p.royalty.MostSeniorTitle != null ? Clean(p.royalty.MostSeniorTitle.def.label) : null);
            w.Name("needs").BeginObject();
            if (p.needs != null)
            {
                if (p.needs.mood != null) w.Prop("mood", Math.Round(p.needs.mood.CurLevelPercentage, 3)).Prop("mood_break_min", Math.Round(p.mindState.mentalBreaker.BreakThresholdMinor, 3));
                if (p.needs.food != null) w.Prop("food", Math.Round(p.needs.food.CurLevelPercentage, 3));
                if (p.needs.rest != null) w.Prop("rest", Math.Round(p.needs.rest.CurLevelPercentage, 3));
                if (p.needs.joy != null) w.Prop("joy", Math.Round(p.needs.joy.CurLevelPercentage, 3));
            }
            w.EndObject();

            WriteMoodThoughts(w, p);

            w.Name("injuries").BeginArray();
            foreach (Hediff h in p.health.hediffSet.hediffs)
            {
                if (!h.Visible) continue;
                w.BeginObject().Prop("label", Clean(h.LabelCap)).Prop("part", h.Part != null ? h.Part.Label : null)
                 .Prop("severity", Math.Round(h.Severity, 3)).Prop("bleeding", h.Bleeding)
                 .Prop("permanent", SafeBool(() => h.IsPermanent()))          // old scars and chronic conditions
                 .Prop("needs_treatment", SafeBool(() => h.TendableNow()))   // a wound a doctor can tend right now
                 .EndObject();
            }
            w.EndArray();

            // compact: {"Crafting":"5 Major","Shooting":"2"}; "disabled" = cannot do this work at all
            w.Name("skills").BeginObject();
            if (p.skills != null)
                foreach (SkillRecord s in p.skills.skills)
                    w.Prop(s.def.defName, s.TotallyDisabled ? "disabled" : s.Level + (s.passion == Passion.None ? "" : " " + s.passion));
            w.EndObject();

            w.Name("traits").BeginArray();
            if (p.story != null)
                foreach (Trait t in p.story.traits.allTraits) w.Value(Clean(t.LabelCap));
            w.EndArray();

            // Work tab: the priorities the player set (or, in simple mode, which work is enabled), plus what the colonist cannot do at all.
            w.Name("work").BeginObject();
            w.Prop("manual_priorities", SafeBool(() => Find.PlaySettings.useWorkPriorities));
            w.Name("priorities").BeginObject();
            var disabled = new List<string>();
            if (p.workSettings != null && p.workSettings.EverWork)
                foreach (WorkTypeDef wt in DefDatabase<WorkTypeDef>.AllDefsListForReading.OrderByDescending(x => x.naturalPriority))
                {
                    if (p.WorkTypeIsDisabled(wt)) { disabled.Add(wt.defName); continue; }
                    int pr = p.workSettings.GetPriority(wt);
                    if (pr > 0) w.Prop(wt.defName, pr);
                }
            w.EndObject();
            w.Name("cannot_do").BeginArray(); foreach (string d in disabled) w.Value(d); w.EndArray();
            w.EndObject();

            // Schedule tab: one assignment per hour of the day, as readable runs ("Sleep 0-5, Anything 6-21, Sleep 22-23").
            if (p.timetable != null && p.timetable.times != null && p.timetable.times.Count == 24)
            {
                var runs = new System.Text.StringBuilder();
                int start = 0;
                for (int h = 1; h <= 24; h++)
                {
                    if (h < 24 && p.timetable.times[h] == p.timetable.times[start]) continue;
                    if (runs.Length > 0) runs.Append(", ");
                    runs.Append(p.timetable.times[start].defName).Append(' ').Append(start).Append(start == h - 1 ? "" : "-" + (h - 1));
                    start = h;
                }
                w.Prop("schedule", runs.ToString());
                w.Prop("schedule_now", SafeString(() => p.timetable.CurrentAssignment.defName));
            }

            w.Name("gear").BeginObject();
            w.Prop("weapon", p.equipment != null && p.equipment.Primary != null ? Clean(p.equipment.Primary.LabelCap) : null);
            w.Name("apparel").BeginArray();
            if (p.apparel != null) foreach (Apparel a in p.apparel.WornApparel) w.Value(Clean(a.LabelCap));
            w.EndArray().EndObject();

            w.Name("relationships").BeginArray();
            if (p.relations != null)
                foreach (DirectPawnRelation r in p.relations.DirectRelations)
                    if (r.otherPawn != null && !r.otherPawn.Dead && r.def != PawnRelationDefOf.Bond)
                        w.BeginObject().Prop("relation", r.def.defName).Prop("with", r.otherPawn.LabelShort).EndObject();
            w.EndArray();
            w.EndObject();
        }

        // ---- threats ---------------------------------------------------------------
        public static string Threats(Map map)
        {
            var w = new JsonWriter().BeginObject();
            w.Name("hostiles_visible").BeginArray();
            if (map != null)
            {
                var groups = new Dictionary<string, int>();
                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p.Dead || p.Downed || !p.HostileTo(Faction.OfPlayer)) continue;
                    if (PawnHidden(p, map)) continue;      // fair mode: only what the player can perceive
                    string key = (p.Faction != null ? p.Faction.Name : "wild") + "|" + p.kindDef.defName;
                    int n; groups.TryGetValue(key, out n); groups[key] = n + 1;
                }
                foreach (var kv in groups)
                {
                    var parts = kv.Key.Split('|');
                    w.BeginObject().Prop("faction", parts[0]).Prop("kind", parts[1]).Prop("count", kv.Value).EndObject();
                }
            }
            w.EndArray();
            w.EndObject();
            return w.ToString();
        }

        // ---- resources -------------------------------------------------------------
        public static string Resources(Map map)
        {
            var w = new JsonWriter().BeginObject();
            if (map != null)
            {
                w.Name("counted").BeginObject();
                var counted = map.resourceCounter.AllCountedAmounts.Where(k => k.Value > 0).OrderByDescending(k => k.Value).ToList();
                foreach (var kv in counted.Take(25)) w.Prop(kv.Key.defName, kv.Value);
                w.EndObject();
                if (counted.Count > 25) w.Prop("more_types_not_listed", counted.Count - 25).Prop("more_types_total_count", counted.Skip(25).Sum(k => k.Value));
                int fed = map.mapPawns.FreeColonistsAndPrisonersSpawnedCount;        // colonists, slaves and prisoners all eat
                w.Prop("people_fed", fed);
                w.Prop("total_nutrition_days_approx", Math.Round(map.resourceCounter.TotalHumanEdibleNutrition / Math.Max(1f, fed * 1.6f), 1));
            }
            return w.EndObject().ToString();
        }

        // ---- map / world tile --------------------------------------------------------
        public static string MapInfo(Map map)
        {
            var w = new JsonWriter().BeginObject();
            if (map != null)
            {
                w.Prop("biome", map.Biome.defName);
                w.Prop("size", map.Size.x + "x" + map.Size.z);
                w.Prop("season", GenLocalDate.Season(map).ToString());
                w.Prop("outdoor_temp_c", Math.Round(map.mapTemperature.OutdoorTemp, 1));
                w.Prop("weather", map.weatherManager.curWeather.defName);
                var tile = Find.WorldGrid[map.Tile] as SurfaceTile;
                if (tile != null)
                {
                    w.Prop("hilliness", tile.hilliness.ToString());
                    w.Prop("avg_temp_c", Math.Round(tile.temperature, 1));
                    w.Prop("rainfall_mm", Math.Round(tile.rainfall));
                    w.Name("roads").BeginArray();
                    if (tile.Roads != null) foreach (var r in tile.Roads) w.Value(r.road.defName);
                    w.EndArray();
                    w.Name("rivers").BeginArray();
                    if (tile.Rivers != null) foreach (var r in tile.Rivers) w.Value(r.river.defName);
                    w.EndArray();
                }
            }
            return w.EndObject().ToString();
        }

        // ---- tile resources (expensive; low cadence) -------------------------------
        /// <summary>Centre of the colony's home area (falls back to the average colonist position, then the map centre).</summary>
        private static IntVec3 ColonyCentre(Map map)
        {
            try
            {
                var home = map.areaManager.Home; long sx = 0, sz = 0; int n = 0;
                foreach (IntVec3 c in home.ActiveCells) { sx += c.x; sz += c.z; n++; }
                if (n > 0) return new IntVec3((int)(sx / n), 0, (int)(sz / n));
                var pawns = map.mapPawns.FreeColonistsSpawned.ToList();
                if (pawns.Count > 0) return new IntVec3((int)pawns.Average(p => p.Position.x), 0, (int)pawns.Average(p => p.Position.z));
            }
            catch { }
            return new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
        }

        /// <summary>Eight-point compass direction as seen on the map (north is up).</summary>
        private static string Compass(double dx, double dz)
        {
            double a = Math.Atan2(dx, dz) * 180.0 / Math.PI; if (a < 0) a += 360;
            return new[] { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" }[(int)Math.Round(a / 45.0) % 8];
        }

        public static IEnumerable<bool> TileSteps(Map map, Action<string> done)
        {
            var w = new JsonWriter().BeginObject();
            int ys = 0;   // time-slicing counter
            if (map == null) { done(w.EndObject().ToString()); yield break; }
            w.Prop("fair_mode", Fair);

            var ore = new SortedDictionary<string, int>();
            var oreCells = new Dictionary<IntVec3, string>();
            var geysers = 0; var trees = new SortedDictionary<string, int>(); var plants = new SortedDictionary<string, int>();
            foreach (Thing t in map.listerThings.AllThings.ToArray())
            {
                if ((++ys & 1023) == 0) yield return true;
                if (!t.Spawned || Hidden(t.Position, map)) continue;
                ThingDef d = t.def;
                if (d.building != null && d.building.isResourceRock && d.building.mineableThing != null)
                {
                    int n; ore.TryGetValue(d.building.mineableThing.defName, out n); ore[d.building.mineableThing.defName] = n + 1;
                    oreCells[t.Position] = d.building.mineableThing.defName;
                }
                else if (d.defName == "SteamGeyser") geysers++;
                else if (t is Plant pl && pl.def.plant != null && pl.Faction == null && pl.def.plant.harvestedThingDef != null)
                {
                    var dict = pl.def.plant.IsTree ? trees : plants;
                    int n; dict.TryGetValue(d.defName, out n); dict[d.defName] = n + 1;
                }
            }
            w.Name("ore_cells").BeginObject(); foreach (var kv in ore) w.Prop(kv.Key, kv.Value); w.EndObject();
            // Veins: connected patches of the same ore among the cells the player can see (cells inside unexplored rock are never counted in fair mode).
            yield return true;
            IntVec3 centre = ColonyCentre(map);
            var seen = new HashSet<IntVec3>(); var veins = new List<KeyValuePair<double, Action<JsonWriter>>>();
            foreach (var kv0 in oreCells)
            {
                if (!seen.Add(kv0.Key)) continue;
                var queue = new Queue<IntVec3>(); queue.Enqueue(kv0.Key); int cells = 0; long sx = 0, sz = 0; string type = kv0.Value;
                while (queue.Count > 0)
                {
                    IntVec3 c = queue.Dequeue(); cells++; sx += c.x; sz += c.z;
                    for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                    {
                        var nb = new IntVec3(c.x + dx, 0, c.z + dz); string nt;
                        if (oreCells.TryGetValue(nb, out nt) && nt == type && seen.Add(nb)) queue.Enqueue(nb);
                    }
                }
                double cx = (double)sx / cells, cz = (double)sz / cells, dist = Math.Sqrt((cx - centre.x) * (cx - centre.x) + (cz - centre.z) * (cz - centre.z));
                string dir = Compass(cx - centre.x, cz - centre.z); int fc = cells; string ft = type; double fd = dist;
                veins.Add(new KeyValuePair<double, Action<JsonWriter>>(dist, x => x.BeginObject().Prop("ore", ft).Prop("cells", fc).Prop("distance", Math.Round(fd)).Prop("direction", dir).EndObject()));
            }
            w.Name("ore_veins").BeginArray(); foreach (var v in veins.OrderBy(v => v.Key).Take(30)) v.Value(w); w.EndArray();
            w.Prop("steam_geysers_visible", geysers);
            w.Name("wild_trees").BeginObject(); foreach (var kv in trees) w.Prop(kv.Key, kv.Value); w.EndObject();
            w.Name("wild_plants_harvestable").BeginObject(); foreach (var kv in plants) w.Prop(kv.Key, kv.Value); w.EndObject();

            var animals = new SortedDictionary<string, int>();
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                if (p.RaceProps.Animal && p.Faction == null && !PawnHidden(p, map))
                { int n; animals.TryGetValue(p.kindDef.defName, out n); animals[p.kindDef.defName] = n + 1; }
            w.Name("wild_animals").BeginObject(); foreach (var kv in animals) w.Prop(kv.Key, kv.Value); w.EndObject();

            int rich = 0, good = 0, poor = 0, none = 0, water = 0;
            foreach (IntVec3 c in map.AllCells)
            {
                if ((++ys & 2047) == 0) yield return true;
                if (Hidden(c, map)) continue;
                TerrainDef td = c.GetTerrain(map);
                if (td.IsWater) { water++; continue; }
                float f = map.fertilityGrid.FertilityAt(c);
                if (f >= 1.4f) rich++; else if (f >= 1.0f) good++; else if (f > 0f) poor++; else none++;
            }
            w.Name("soil_cells_visible").BeginObject().Prop("rich_fertile", rich).Prop("normal_fertile", good).Prop("poor", poor).Prop("barren", none).Prop("water", water).EndObject();
            done(w.EndObject().ToString());
        }

        // ---- quests ----------------------------------------------------------------
        public static string Quests()
        {
            var w = new JsonWriter().BeginObject();
            var all = Find.QuestManager.QuestsListForReading;
            w.Name("offered").BeginArray();
            foreach (Quest q in all) if (q.State == QuestState.NotYetAccepted && !q.hidden && !q.dismissed) WriteQuest(w, q, true);
            w.EndArray();
            w.Name("active").BeginArray();
            foreach (Quest q in all) if (q.State == QuestState.Ongoing && !q.hidden) WriteQuest(w, q, false);
            w.EndArray();
            return w.EndObject().ToString();
        }

        private static void WriteQuest(JsonWriter w, Quest q, bool withChoices)
        {
            w.BeginObject();
            w.Prop("id", q.id).Prop("name", Clean(q.name)).Prop("state", q.State.ToString());
            w.Prop("description", Clean(q.description.Resolve()));
            if (!Fair) w.Prop("threat_points", Math.Round(q.points)).Prop("challenge_rating", q.challengeRating);
            w.Prop("ticks_until_expiry", q.TicksUntilExpiry);
            w.Prop("appeared_tick", q.appearanceTick);
            w.Name("factions").BeginArray();
            foreach (Faction f in q.InvolvedFactions) if (f != null && !f.Hidden) w.Value(f.Name);
            w.EndArray();
            if (!Fair) { w.Name("tags").BeginArray(); foreach (string t in q.tags) w.Value(t); w.EndArray(); }

            if (withChoices)
            {
                w.Name("requirements").BeginArray();
                foreach (QuestPart part in q.PartsListForReading)
                {
                    var req = part as QuestPart_RequirementsToAccept;
                    if (req == null) continue;
                    AcceptanceReport r = req.CanAccept();
                    w.BeginObject().Prop("type", part.GetType().Name).Prop("met", r.Accepted).Prop("reason", Clean(r.Reason)).EndObject();
                }
                w.EndArray();
            }

            w.Name("reward_choices").BeginArray();
            foreach (QuestPart part in q.PartsListForReading)
            {
                var choice = part as QuestPart_Choice;
                if (choice == null) continue;
                for (int i = 0; i < choice.choices.Count; i++)
                {
                    w.BeginObject().Prop("option", i + 1).Prop("already_chosen", choice.choiceUsed);
                    double value = 0;
                    w.Name("rewards").BeginArray();
                    foreach (Reward r in choice.choices[i].rewards) { WriteReward(w, r); value += r.TotalMarketValue; }
                    w.EndArray();
                    w.Prop("total_market_value", Math.Round(value));
                    w.EndObject();
                }
            }
            w.EndArray();
            w.EndObject();
        }

        private static void WriteReward(JsonWriter w, Reward r)
        {
            w.BeginObject().Prop("type", r.GetType().Name).Prop("market_value", Math.Round(r.TotalMarketValue));
            var items = r as Reward_Items;
            if (items != null)
            {
                w.Name("items").BeginArray();
                foreach (Thing t in items.ItemsListForReading)
                    w.BeginObject().Prop("item", t.def.defName).Prop("label", Clean(t.LabelNoCount)).Prop("count", t.stackCount).EndObject();
                w.EndArray();
            }
            string desc = null;
            try { desc = Clean(r.GetDescription(default(RewardsGeneratorParams))); } catch { }
            w.Prop("description", desc);
            w.EndObject();
        }

        // ---- queued incidents ------------------------------------------------------
        public static string Incidents()
        {
            var w = new JsonWriter().BeginObject();
            // Queued incidents are future events the player cannot know about: hidden unless fair mode is off.
            w.Prop("available", !Fair);
            if (Fair)
                w.Prop("reason", "Queued storyteller incidents are future events; hidden while fair mode is on.");
            else
            {
                w.Name("queued").BeginArray();
                int now = Find.TickManager.TicksGame;
                foreach (QueuedIncident qi in Find.Storyteller.incidentQueue)
                    w.BeginObject().Prop("incident", qi.FiringIncident.def.defName).Prop("fires_in_ticks", qi.FireTick - now)
                     .Prop("points", Math.Round(qi.FiringIncident.parms.points)).EndObject();
                w.EndArray();
            }
            return w.EndObject().ToString();
        }
    }
}
