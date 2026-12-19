using System;
using System.Collections.Generic;
using System.Linq;
using RimBridge.Core;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBridge
{
    public static partial class Collectors
    {
        /// <summary>Fair mode = ON unless the player explicitly turned it off in Mod Settings.</summary>
        public static bool Fair { get { return BridgeMod.Settings == null || !BridgeMod.Settings.revealAll; } }
        public static bool Hidden(IntVec3 c, Map map) { return Fair && c.Fogged(map); }

        /// <summary>A pawn the player cannot perceive: on a fogged cell, or invisible (e.g. Anomaly entities) while fair mode is on.</summary>
        public static bool PawnHidden(Pawn p, Map map)
        {
            if (!Fair) return false;
            if (p.Position.Fogged(map)) return true;
            try { return p.IsHiddenFromPlayer(); } catch { return false; }
        }

        /// <summary>Every free colonist the player controls, wherever they are (any map, caravans, transporters).</summary>
        /// <summary>Free colonists and slaves (the game counts slaves as free colonists); kind is told apart by IsSlaveOfColony.</summary>
        public static List<Pawn> AllColonists()
        {
            return PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.ToList();
        }

        /// <summary>Free colonists, slaves and prisoners of the colony (on maps, in caravans and in transit), colonists first.</summary>
        public static List<Pawn> AllPeople()
        {
            var list = AllColonists();
            foreach (Pawn p in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_SlavesOfColony) if (!list.Contains(p)) list.Add(p);
            foreach (Pawn p in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_PrisonersOfColony) if (!list.Contains(p)) list.Add(p);
            return list;
        }

        public static string LocationOf(Pawn p)
        {
            if (p.Map != null) return "map " + p.Map.uniqueID + (p.Map.IsPlayerHome ? " (home)" : "");
            Caravan c = p.GetCaravan();
            if (c != null) return "caravan " + Clean(c.LabelCap);
            return "in transit";
        }

        /// <summary>A room the player has not revealed yet (e.g. a sealed cavity inside a mountain).</summary>
        public static bool RoomHidden(Room r, Map map)
        {
            if (!Fair) return false;
            foreach (IntVec3 c in r.Cells) return c.Fogged(map);
            return false;
        }

        /// <summary>The map detailed sections describe: the player's home map, not wherever the camera happens to be.</summary>
        public static Map PrimaryMap() { return Find.AnyPlayerHomeMap ?? Find.CurrentMap; }

        private static int Idx(IntVec3 c, Map map) { return c.z * map.Size.x + c.x; }

        // ---- world: time + factions --------------------------------------------------
        public static string World(Map map)
        {
            var w = new JsonWriter().BeginObject();
            if (map != null)
            {
                float glow = map.skyManager.CurSkyGlow;
                w.Name("time").BeginObject()
                 .Prop("hour", GenLocalDate.HourInteger(map)).Prop("day_of_year", GenLocalDate.DayOfYear(map))
                 .Prop("year", GenLocalDate.Year(map)).Prop("season", GenLocalDate.Season(map).ToString())
                 .Prop("day_percent", Math.Round(GenLocalDate.DayPercent(map), 3)).Prop("sky_glow", Math.Round(glow, 2))
                 .Prop("is_night", glow < 0.3f).EndObject();
            }
            var factions = Find.FactionManager.AllFactionsVisible.Where(f => !f.IsPlayer).ToList();
            w.Name("factions").BeginArray();
            foreach (Faction f in factions)
            {
                w.BeginObject().Prop("name", f.Name).Prop("def", f.def.defName)
                 .Prop("relation_to_player", f.PlayerRelationKind.ToString()).Prop("goodwill", f.PlayerGoodwill)
                 .Prop("tech_level", f.def.techLevel.ToString()).Prop("permanent_enemy", f.def.permanentEnemy)
                 .Prop("defeated", f.defeated).Prop("leader", f.leader != null ? f.leader.LabelShort : null);
                w.Name("hostile_to").BeginArray();
                foreach (Faction o in factions) if (o != f && f.RelationKindWith(o) == FactionRelationKind.Hostile) w.Value(o.Name);
                w.EndArray();
                w.Name("allied_with").BeginArray();
                foreach (Faction o in factions) if (o != f && f.RelationKindWith(o) == FactionRelationKind.Ally) w.Value(o.Name);
                w.EndArray();
                w.EndObject();
            }
            w.EndArray();
            return w.EndObject().ToString();
        }

        // ---- environment: room temps, terrain, water, pollution (low cadence) -----------
        public static IEnumerable<bool> EnvironmentSteps(Map map, Action<string> done)
        {
            var w = new JsonWriter().BeginObject();
            int ys = 0;   // time-slicing counter
            if (map == null) { done(w.EndObject().ToString()); yield break; }
            int mw = map.Size.x, mh = map.Size.z;
            w.Prop("fair_mode", Fair);

            // temperatures by place: outdoors first, then each room by role, numbered ("Bedroom 1", "Bedroom 2").
            // The game computes room temperature itself (Room.Temperature).
            w.Name("temperatures_by_place").BeginArray();
            w.BeginObject().Prop("name", "Outdoors").Prop("kind", "outdoors").Prop("temperature_c", Math.Round(map.mapTemperature.OutdoorTemp, 1)).EndObject();
            var roleCounts = new Dictionary<string, int>();
            int shown = 0;
            foreach (Room r in map.regionGrid.AllRooms.Where(x => x.ProperRoom && !x.IsDoorway && !x.TouchesMapEdge && x.CellCount >= 1 && !RoomHidden(x, map)).OrderBy(x => x.Role != null ? x.Role.label : "").ThenByDescending(x => x.CellCount))
            {
                if (shown++ >= 40) break;
                string role = r.Role != null ? Clean(r.Role.label) : "room";
                role = string.IsNullOrEmpty(role) ? "Room" : char.ToUpperInvariant(role[0]) + role.Substring(1);
                int n; roleCounts.TryGetValue(role, out n); roleCounts[role] = ++n;
                double sx = 0, sz = 0; int cnt = 0;
                foreach (IntVec3 c in r.Cells) { sx += c.x; sz += c.z; if (++cnt >= 400) break; }
                w.BeginObject().Prop("name", role + " " + n).Prop("kind", "room").Prop("role", role).Prop("cells", r.CellCount)
                 .Prop("temperature_c", Math.Round(r.Temperature, 1)).Prop("outdoor_temperature_used", r.UsesOutdoorTemperature)
                 .Prop("center_x", cnt == 0 ? 0 : Math.Round(sx / cnt)).Prop("center_z", cnt == 0 ? 0 : Math.Round(sz / cnt))
                 .Prop("beds", r.ContainedBeds.Count());
                w.Name("owners").BeginArray();
                foreach (Pawn p in r.Owners) w.Value(p.LabelShort);
                w.EndArray().EndObject();
            }
            w.EndArray();

            // outdoor temperature spread across visible cells (sampled)
            double tmin = double.MaxValue, tmax = double.MinValue, tsum = 0; int tn = 0;
            var terr = new SortedDictionary<string, int>();
            var terrInfo = new Dictionary<string, TerrainDef>();
            var water = new bool[mw * mh];
            int lake = 0, river = 0, polluted = 0, visible = 0;
            bool pollutionActive = ModsConfig.BiotechActive;
            foreach (IntVec3 c in map.AllCells)
            {
                if ((++ys & 1023) == 0) yield return true;
                if (Hidden(c, map)) continue;
                visible++;
                TerrainDef td = c.GetTerrain(map);
                int n; terr.TryGetValue(td.defName, out n); terr[td.defName] = n + 1; terrInfo[td.defName] = td;
                if (td.IsWater) { water[Idx(c, map)] = true; if (td.IsRiver) river++; else lake++; }
                if (pollutionActive && map.pollutionGrid.IsPolluted(c)) polluted++;
                if ((c.x & 3) == 0 && (c.z & 3) == 0 && !c.Roofed(map))
                {
                    double t = c.GetTemperature(map);
                    if (t < tmin) tmin = t; if (t > tmax) tmax = t; tsum += t; tn++;
                }
            }
            w.Name("outdoor_temperature_c").BeginObject();
            if (tn > 0) w.Prop("min", Math.Round(tmin, 1)).Prop("max", Math.Round(tmax, 1)).Prop("avg", Math.Round(tsum / tn, 1));
            w.EndObject();

            w.Name("terrain").BeginArray();
            foreach (var kv in terr.OrderByDescending(k => k.Value))
            {
                TerrainDef td = terrInfo[kv.Key];
                w.BeginObject().Prop("terrain", kv.Key).Prop("cells", kv.Value).Prop("fertility", Math.Round(td.fertility, 2))
                 .Prop("water", td.IsWater).Name("affordances").BeginArray();
                foreach (TerrainAffordanceDef a in td.affordances) w.Value(a.defName);
                w.EndArray().EndObject();
            }
            w.EndArray();

            var bodies = GridMath.ComponentSizes(water, mw, mh);
            w.Name("water").BeginObject().Prop("lake_or_sea_cells", lake).Prop("river_cells", river)
             .Prop("water_bodies", bodies.Count).Name("largest_bodies_cells").BeginArray();
            foreach (int s in bodies.Take(3)) w.Value(s);
            w.EndArray().EndObject();

            w.Name("pollution").BeginObject().Prop("active", pollutionActive);
            if (pollutionActive) w.Prop("polluted_cells", polluted).Prop("percent_of_visible", visible == 0 ? 0 : Math.Round(100.0 * polluted / visible, 1));
            w.EndObject();
            done(w.EndObject().ToString());
        }

        // ---- access: what colonists may / can interact with (low cadence) ----------------
        private sealed class Access { public int Total, Reachable, Unreachable, InHome, Forbidden; }

        private static void WriteAccess(JsonWriter w, string name, Access a)
        {
            w.Name(name).BeginObject().Prop("visible", a.Total).Prop("reachable", a.Reachable).Prop("unreachable", a.Unreachable)
             .Prop("inside_home_area", a.InHome).Prop("forbidden", a.Forbidden).EndObject();
        }

        private static bool ReachableNear(Map map, IntVec3 c)
        {
            if (map.reachability.CanReachColony(c)) return true;
            foreach (IntVec3 d in GenAdj.CardinalDirections)
            {
                IntVec3 n = c + d;
                if (n.InBounds(map) && map.reachability.CanReachColony(n)) return true;
            }
            return false;
        }

        public static IEnumerable<bool> AccessSteps(Map map, Action<string> done)
        {
            var w = new JsonWriter().BeginObject();
            int ys = 0;   // time-slicing counter
            if (map == null) { done(w.EndObject().ToString()); yield break; }
            w.Prop("fair_mode", Fair);
            Area home = map.areaManager.Home;
            w.Prop("home_area_cells", home.TrueCount);

            w.Name("colonist_restrictions").BeginArray();
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
            {
                Area a = p.playerSettings != null ? p.playerSettings.EffectiveAreaRestrictionInPawnCurrentMap : null;
                w.BeginObject().Prop("name", p.LabelShort).Prop("allowed_area", a != null ? a.Label : "Unrestricted")
                 .Prop("allowed_cells", a != null ? a.TrueCount : map.Size.x * map.Size.z).Prop("can_reach_colony", map.reachability.CanReachColony(p.Position)).EndObject();
            }
            w.EndArray();

            var ore = new Access(); var trees = new Access(); var plants = new Access(); var items = new Access();
            var forbiddenByDef = new Dictionary<string, int>();
            foreach (Thing t in map.listerThings.AllThings.ToArray())
            {
                if ((++ys & 255) == 0) yield return true;   // reachability checks are the costly part
                if (!t.Spawned) continue;
                IntVec3 c = t.Position;
                if (Hidden(c, map)) continue;
                ThingDef d = t.def;
                Access target = null; bool near = false;
                if (d.building != null && d.building.isResourceRock) { target = ore; near = true; }
                else if (t is Plant pl && pl.Faction == null && pl.def.plant != null && pl.def.plant.harvestedThingDef != null) target = pl.def.plant.IsTree ? trees : plants;
                else if (d.category == ThingCategory.Item && d.EverHaulable) target = items;
                if (target == null) continue;
                target.Total++;
                if (near ? ReachableNear(map, c) : map.reachability.CanReachColony(c)) target.Reachable++; else target.Unreachable++;
                if (home[c]) target.InHome++;
                if (target == items && t.IsForbidden(Faction.OfPlayer))
                {
                    target.Forbidden++;
                    int n; forbiddenByDef.TryGetValue(d.defName, out n); forbiddenByDef[d.defName] = n + t.stackCount;
                }
            }
            WriteAccess(w, "ore", ore); WriteAccess(w, "trees", trees); WriteAccess(w, "wild_plants", plants); WriteAccess(w, "items_on_ground", items);
            w.Name("forbidden_items_by_def").BeginObject();
            foreach (var kv in forbiddenByDef.OrderByDescending(k => k.Value).Take(10)) w.Prop(kv.Key, kv.Value);
            w.EndObject();
            done(w.EndObject().ToString());
        }
    }

    /// <summary>
    /// Spreads the expensive per-cell growth evaluation over many frames (a few map rows per update)
    /// so there is no frame hitch, and works while the game is paused.
    /// </summary>
    public sealed class GrowthJob
    {
        private const int RowsPerStep = 5;
        private readonly Map map;
        private readonly bool fair;
        private readonly int w, h;
        private readonly List<ThingDef> crops;
        private readonly float[][] vals;
        private readonly bool[] known;
        private int nextRow;
        public bool Done { get { return nextRow >= h; } }

        public GrowthJob(Map map, List<ThingDef> crops, bool fair)
        {
            this.map = map; this.crops = crops; this.fair = fair;
            w = map.Size.x; h = map.Size.z;
            known = new bool[w * h];
            vals = crops.Select(_ => new float[w * h]).ToArray();
        }

        public void Step()
        {
            for (int r = 0; r < RowsPerStep && nextRow < h; r++, nextRow++)
            {
                int z = nextRow;
                for (int x = 0; x < w; x++)
                {
                    var c = new IntVec3(x, 0, z);
                    int i = z * w + x;
                    if (fair && c.Fogged(map)) { known[i] = false; continue; }
                    known[i] = true;
                    float fert = map.fertilityGrid.FertilityAt(c);
                    for (int k = 0; k < crops.Count; k++)
                    {
                        ThingDef crop = crops[k];
                        // canWipePlantsExceptTree=true: wild grass/bushes can be cleared when sowing, trees block. Temperature is NOT part of the grid.
                        if (!crop.CanEverPlantAt(c, map, true, false)) { vals[k][i] = -1f; continue; }
                        vals[k][i] = Math.Max(0f, PlantUtility.GrowthRateFactorFor_Fertility(crop, fert));
                    }
                }
            }
        }

        public void Build(out string sectionJson, Dictionary<string, string> extras)
        {
            var wr = new JsonWriter().BeginObject();
            wr.Prop("fair_mode", fair).Prop("map_size", w + "x" + h);
            wr.Prop("legend", "grid rows are z=0 first, columns x=0 first. '?'=not visible, '.'=cannot grow here, digit d = growth factor in [d*0.15,(d+1)*0.15) (6 ~ normal 0.9-1.05, 9 = >=1.35). Value = fertility growth factor for that crop (what the fertility overlay shows; wild grass counts as clearable, trees block). Multiply by temperature_factor_now for current growth speed.");
            wr.Name("crops").BeginArray();
            Pawn anchor = map.mapPawns.FreeColonistsSpawned.FirstOrDefault();
            double cx = anchor != null ? anchor.Position.x : w / 2.0, cz = anchor != null ? anchor.Position.z : h / 2.0;
            for (int k = 0; k < crops.Count; k++)
            {
                ThingDef crop = crops[k]; float[] v = vals[k];
                int growable = 0, good = 0, visible = 0; double sum = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    if (!known[i]) continue;
                    visible++;
                    if (v[i] >= 0f) { growable++; sum += v[i]; if (v[i] >= 0.9f) good++; }
                }
                int bw, bh;
                float[] blocks = GridMath.BlockAverages(v, known, w, h, 25, out bw, out bh);
                var allKnown = Enumerable.Repeat(true, blocks.Length).ToArray();
                wr.BeginObject().Prop("crop", crop.defName).Prop("label", Collectors.Clean(crop.label))
                  .Prop("growing_season_now", PlantUtility.GrowthSeasonNow(map, crop))
                  .Prop("visible_cells", visible).Prop("growable_cells", growable).Prop("good_cells_factor_ge_0_9", good)
                  .Prop("avg_factor_on_growable", growable == 0 ? 0 : Math.Round(sum / growable, 3))
                  .Prop("temperature_factor_now", Math.Round(PlantUtility.GrowthRateFactorFor_Temperature(crop, map.mapTemperature.OutdoorTemp), 2))
                  .Prop("outdoor_temp_c", Math.Round(map.mapTemperature.OutdoorTemp, 1))
                  .Prop("optimal_temp_c", Math.Round(crop.plant.minOptimalGrowthTemperature) + " to " + Math.Round(crop.plant.maxOptimalGrowthTemperature))
                  .Prop("coarse_grid_25x25_blocks", GridMath.EncodeRows(blocks, allKnown, bw, bh));
                wr.Name("best_areas").BeginArray();
                foreach (RimBridge.Core.Region rg in GridMath.FindRegions(v, known, w, h, 0.9f, 12, 6))
                {
                    double dist = Math.Sqrt((rg.CenterX - cx) * (rg.CenterX - cx) + (rg.CenterZ - cz) * (rg.CenterZ - cz));
                    wr.BeginObject().Prop("cells", rg.Cells).Prop("avg_factor", Math.Round(rg.AvgValue, 2))
                      .Prop("center_x", Math.Round(rg.CenterX)).Prop("center_z", Math.Round(rg.CenterZ))
                      .Prop("bbox", rg.MinX + "," + rg.MinZ + " to " + rg.MaxX + "," + rg.MaxZ)
                      .Prop("distance_from_colonists", Math.Round(dist)).EndObject();
                }
                wr.EndArray();
                wr.Name("rich_soil_patches").BeginArray();
                foreach (RimBridge.Core.Region rg in GridMath.FindRegions(v, known, w, h, 1.2f, 8, 8))
                {
                    double dist = Math.Sqrt((rg.CenterX - cx) * (rg.CenterX - cx) + (rg.CenterZ - cz) * (rg.CenterZ - cz));
                    wr.BeginObject().Prop("cells", rg.Cells).Prop("avg_factor", Math.Round(rg.AvgValue, 2))
                      .Prop("center_x", Math.Round(rg.CenterX)).Prop("center_z", Math.Round(rg.CenterZ))
                      .Prop("bbox", rg.MinX + "," + rg.MinZ + " to " + rg.MaxX + "," + rg.MaxZ)
                      .Prop("distance_from_colonists", Math.Round(dist)).EndObject();
                }
                wr.EndArray().EndObject();
                extras["growth_grid:" + crop.defName] = new JsonWriter().BeginObject().Prop("crop", crop.defName).Prop("width", w).Prop("height", h)
                    .Prop("rows", GridMath.EncodeRows(v, known, w, h)).EndObject().ToString();
            }
            wr.EndArray();
            sectionJson = wr.EndObject().ToString();
        }
    }
}
