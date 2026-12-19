using System;
using System.Collections.Generic;
using System.Linq;
using RimBridge.Core;
using RimWorld;
using Verse;

namespace RimBridge
{
    /// <summary>
    /// Rooms and beds, active game conditions, DLC systems and colony logistics (defense, storage, work backlogs, spoilage).
    /// Everything here is information the player can see in the game; fogged rooms and items are left out while fair mode is on,
    /// like in the other collectors.
    /// </summary>
    public static partial class Collectors
    {
        private static double R1(double v) { return Math.Round(v, 1); }

        // ---- rooms and beds ---------------------------------------------------------
        public static IEnumerable<bool> RoomSteps(Map map, Action<string> done)
        {
            var w = new JsonWriter().BeginObject();
            if (map == null) { done(w.EndObject().ToString()); yield break; }
            var rooms = map.regionGrid.AllRooms
                .Where(r => !r.TouchesMapEdge && !r.IsDoorway && r.CellCount > 0 && r.ProperRoom && !RoomHidden(r, map)).ToList();
            w.Prop("room_count", rooms.Count);
            yield return true;
            w.Name("rooms").BeginArray();
            foreach (Room room in rooms.OrderBy(r => r.Role == RoomRoleDefOf.None ? 1 : 0).ThenByDescending(r => r.CellCount).Take(80))
            {
                Room r = room;
                w.Item(x =>
                {
                    x.BeginObject().Prop("role", Clean(r.Role != null ? r.Role.label : null)).Prop("cells", r.CellCount).Prop("temperature_c", R1(r.Temperature));
                    Action<string, RoomStatDef, bool> stat = (name, def, stage) =>
                    {
                        float v = r.GetStat(def); x.Prop(name, Math.Round(v, 2));
                        if (stage) { string lbl = SafeString(() => Clean(def.GetScoreStage(v).label)); if (lbl != null) x.Prop(name + "_stage", lbl); }
                    };
                    stat("impressiveness", RoomStatDefOf.Impressiveness, true); stat("beauty", RoomStatDefOf.Beauty, true);
                    stat("cleanliness", RoomStatDefOf.Cleanliness, true); stat("space", RoomStatDefOf.Space, true); stat("wealth", RoomStatDefOf.Wealth, false);
                    x.Prop("prison_cell", r.IsPrisonCell).Prop("beds", r.ContainedBeds.Count());
                    // furniture and decoration that make up the room's impressiveness (end tables, dressers, lamps, plants, statues, ...)
                    var furniture = new SortedDictionary<string, int>();
                    foreach (Thing t in r.ContainedAndAdjacentThings)
                    {
                        var b = t as Building; if (b == null || b.def.IsWall || b is Building_Door || b.def.building == null || b.def.building.isNaturalRock) continue;
                        if (b.def.passability == Traversability.Impassable && b.def.fillPercent >= 0.9f) continue;     // wall-like blocks
                        if (b.def.defName.Contains("Conduit") || b.def.defName.Contains("Pipe")) continue;           // wiring and pipes are not furniture
                        if (b is Building_Bed ab && ab.def.building != null && !ab.def.building.bed_humanlike) continue;  // animal beds
                        string label = Clean(b.def.label); if (string.IsNullOrEmpty(label)) continue;
                        int fn; furniture.TryGetValue(label, out fn); furniture[label] = fn + 1;
                    }
                    x.Name("furniture").BeginObject(); foreach (var kv in furniture.OrderByDescending(k => k.Value).ThenBy(k => k.Key).Take(14)) x.Prop(kv.Key, kv.Value); x.EndObject();
                    x.Name("owners").BeginArray(); foreach (Pawn p in r.Owners) x.Value(p.LabelShort); x.EndArray();
                    x.EndObject();
                });
                yield return true;                                  // one room per step: the stats of a room are expensive
            }
            w.EndArray();

            w.Name("beds").BeginArray();
            int animalSpots = 0, n = 0;
            foreach (Building_Bed b in map.listerBuildings.allBuildingsColonist.OfType<Building_Bed>())
            {
                Building_Bed bed = b;
                if (bed.def.building != null && !bed.def.building.bed_humanlike) { animalSpots++; continue; }   // animal sleeping spots are not listed
                if (++n > 150) break;
                if (n % 8 == 0) yield return true;
                Room room = SafeRoom(bed);
                if (Fair && room != null && RoomHidden(room, map)) continue;
                w.Item(x =>
                {
                    x.BeginObject().Prop("bed", Clean(bed.def.label)).Prop("medical", bed.Medical).Prop("for_prisoners", bed.ForPrisoners).Prop("for_slaves", bed.ForSlaves);
                    x.Name("owners").BeginArray(); foreach (Pawn p in bed.OwnersForReading) x.Value(p.LabelShort); x.EndArray();
                    if (room != null)
                    {
                        x.Prop("room_role", Clean(room.Role != null ? room.Role.label : null));
                        string imp = SafeString(() => Clean(RoomStatDefOf.Impressiveness.GetScoreStage(room.GetStat(RoomStatDefOf.Impressiveness)).label));
                        if (imp != null) x.Prop("room_impressiveness", imp);
                    }
                    x.EndObject();
                });
            }
            w.EndArray().Prop("animal_sleeping_spots", animalSpots);
            done(w.EndObject().ToString());
        }

        private static Room SafeRoom(Building_Bed bed) { try { return bed.GetRoom(); } catch { return null; } }

        // ---- game conditions and the calendar ------------------------------------------
        private static void WriteConditions(JsonWriter w, string name, GameConditionManager gcm)
        {
            w.Name(name).BeginArray();
            if (gcm != null)
                foreach (GameCondition c in gcm.ActiveConditions)
                {
                    GameCondition cond = c;
                    w.Item(x =>
                    {
                        x.BeginObject().Prop("def", cond.def.defName).Prop("label", Clean(cond.LabelCap)).Prop("permanent", cond.Permanent);
                        if (!cond.Permanent) { int left = cond.TicksLeft; x.Prop("ticks_left", left).Prop("hours_left", R1(left / 2500.0)); }
                        x.EndObject();
                    });
                }
            w.EndArray();
        }

        public static string Conditions(Map map)
        {
            var w = new JsonWriter().BeginObject();
            WriteConditions(w, "map", map != null ? map.gameConditionManager : null);
            WriteConditions(w, "world", Find.World != null ? Find.World.gameConditionManager : null);
            if (map != null)
                w.Prop("season", GenLocalDate.Season(map).ToString()).Prop("day_of_season", GenLocalDate.DayOfSeason(map) + 1).Prop("days_per_season", GenDate.DaysPerSeason)
                 .Prop("year", GenLocalDate.Year(map));
            w.Prop("note", "Only conditions that are active now. The game has no forecast, and the next weather or event is not known to the player.");
            return w.EndObject().ToString();
        }

        // ---- DLC systems: Biotech, Ideology, Royalty --------------------------------------
        public static string Dlc(Map map)
        {
            var w = new JsonWriter().BeginObject();
            w.Prop("biotech", ModsConfig.BiotechActive).Prop("ideology", ModsConfig.IdeologyActive).Prop("royalty", ModsConfig.RoyaltyActive);
            var colonists = AllPeople();

            if (ModsConfig.BiotechActive)
            {
                w.Name("xenotypes").BeginArray();
                foreach (Pawn p in colonists)
                {
                    Pawn pawn = p;
                    if (pawn.genes == null) continue;
                    w.Item(x =>
                    {
                        x.BeginObject().Prop("name", pawn.LabelShort).Prop("kind", pawn.IsPrisonerOfColony ? "prisoner" : pawn.IsSlaveOfColony ? "slave" : "colonist").Prop("xenotype", Clean(pawn.genes.XenotypeLabelCap));
                        x.Name("genes").BeginArray();
                        foreach (Gene g in pawn.genes.GenesListForReading.Where(g => g.Active).Take(40)) x.Value(Clean(g.LabelCap));
                        x.EndArray().EndObject();
                    });
                }
                w.EndArray();
                w.Name("mechanitors").BeginArray();
                foreach (Pawn p in colonists.Where(p => p.mechanitor != null))
                {
                    Pawn pawn = p;
                    w.Item(x =>
                    {
                        x.BeginObject().Prop("name", pawn.LabelShort).Prop("bandwidth_total", pawn.mechanitor.TotalBandwidth).Prop("bandwidth_used", pawn.mechanitor.UsedBandwidth);
                        x.Name("controlled_mechs").BeginArray(); foreach (Pawn m in pawn.mechanitor.ControlledPawns) x.Value(Clean(m.LabelShort)); x.EndArray();
                        x.EndObject();
                    });
                }
                w.EndArray();
                w.Name("colony_mechs").BeginArray();
                if (map != null) foreach (Pawn m in map.mapPawns.SpawnedColonyMechs.Take(60)) w.Value(Clean(m.LabelShort));
                w.EndArray();
            }

            if (ModsConfig.IdeologyActive && Faction.OfPlayer.ideos != null && Faction.OfPlayer.ideos.PrimaryIdeo != null)
            {
                Ideo ideo = Faction.OfPlayer.ideos.PrimaryIdeo;
                w.Name("ideoligion").BeginObject().Prop("name", Clean(ideo.name)).Prop("culture", Clean(ideo.culture != null ? ideo.culture.label : null));
                w.Name("memes").BeginArray(); foreach (MemeDef m in ideo.memes) w.Value(Clean(m.label)); w.EndArray();
                w.Name("precepts").BeginArray(); foreach (string pr in ideo.PreceptsListForReading.Select(x => Clean(x.LabelCap)).Distinct().Take(80)) w.Value(pr); w.EndArray();
                w.Name("roles").BeginArray();
                foreach (Precept_Role role in ideo.RolesListForReading)
                {
                    Precept_Role rl = role;
                    w.BeginObject().Prop("role", Clean(rl.LabelCap)); w.Name("pawns").BeginArray(); foreach (Pawn p in rl.ChosenPawns()) w.Value(p.LabelShort); w.EndArray().EndObject();
                }
                w.EndArray().EndObject();
            }

            if (ModsConfig.RoyaltyActive)
            {
                w.Name("royalty_colonists").BeginArray();
                foreach (Pawn p in colonists)
                {
                    Pawn pawn = p;
                    if (pawn.royalty == null) continue;
                    RoyalTitle title = pawn.royalty.MostSeniorTitle;
                    int psylink = SafeInt(() => pawn.GetPsylinkLevel());
                    if (title == null && psylink == 0 && pawn.royalty.AllFactionPermits.Count == 0) continue;
                    w.Item(x =>
                    {
                        x.BeginObject().Prop("name", pawn.LabelShort);
                        if (title != null) x.Prop("title", Clean(title.def.GetLabelFor(pawn))).Prop("faction", title.faction != null ? title.faction.Name : null).Prop("favor", pawn.royalty.GetFavor(title.faction));
                        if (psylink > 0) x.Prop("psylink_level", psylink);
                        x.Name("permits").BeginArray(); foreach (FactionPermit fp in pawn.royalty.AllFactionPermits) x.Value(Clean(fp.Permit.LabelCap)); x.EndArray();
                        x.EndObject();
                    });
                }
                w.EndArray();
            }
            return w.EndObject().ToString();
        }

        private static int SafeInt(Func<int> f) { try { return f(); } catch { return 0; } }

        // ---- logistics: defense, storage, backlogs, spoilage ---------------------------------
        public static IEnumerable<bool> LogisticsSteps(Map map, Action<string> done)
        {
            var w = new JsonWriter().BeginObject();
            if (map == null) { done(w.EndObject().ToString()); yield break; }

            // defense
            var turrets = new SortedDictionary<string, int>(); int traps = 0; var barriers = new SortedDictionary<string, int>();
            int step = 0;
            foreach (Building b in map.listerBuildings.allBuildingsColonist)
            {
                if (++step % 400 == 0) yield return true;
                ThingDef d = b.def;
                if (d.building != null && d.building.IsTurret) { int n; turrets.TryGetValue(Clean(d.label), out n); turrets[Clean(d.label)] = n + 1; }
                else if (d.building != null && d.building.isTrap) traps++;
                else if (d.IsWall || (d.building != null && d.passability == Traversability.Impassable && !d.building.isNaturalRock && (d.defName.Contains("Barricade") || d.defName.Contains("Sandbags")))) { int n; barriers.TryGetValue(Clean(d.label), out n); barriers[Clean(d.label)] = n + 1; }
            }
            yield return true;
            w.Name("defense").BeginObject();
            w.Name("turrets").BeginObject(); foreach (var kv in turrets) w.Prop(kv.Key, kv.Value); w.EndObject();
            w.Prop("traps", traps);
            w.Name("walls_and_barricades").BeginObject(); foreach (var kv in barriers.OrderByDescending(k => k.Value).Take(10)) w.Prop(kv.Key, kv.Value); w.EndObject();
            w.EndObject();

            // storage
            w.Name("storage").BeginObject();
            w.Name("stockpiles").BeginArray();
            foreach (Zone z in map.zoneManager.AllZones)
            {
                Zone_Stockpile sp = z as Zone_Stockpile; if (sp == null) continue;
                w.Item(x => x.BeginObject().Prop("name", Clean(sp.label)).Prop("cells", sp.cells.Count).Prop("priority", sp.settings.Priority.ToString())
                              .Prop("allows", SafeString(() => Clean(sp.settings.filter.Summary))).Prop("stored_stacks", sp.AllContainedThings.Count()).EndObject());
            }
            w.EndArray();
            w.Name("shelves").BeginArray();
            foreach (Building_Storage s in map.listerBuildings.allBuildingsColonist.OfType<Building_Storage>().Take(60))
            {
                Building_Storage st = s;
                w.Item(x => x.BeginObject().Prop("storage", Clean(st.def.label)).Prop("priority", st.settings.Priority.ToString())
                              .Prop("allows", SafeString(() => Clean(st.settings.filter.Summary))).Prop("stored_stacks", st.slotGroup != null ? st.slotGroup.HeldThings.Count() : 0).EndObject());
            }
            w.EndArray().EndObject();

            yield return true;
            // work backlogs
            w.Name("backlogs").BeginObject();
            w.Prop("items_to_haul", SafeInt(() => map.listerHaulables.ThingsPotentiallyNeedingHauling().Count));
            w.Prop("filth_to_clean", SafeInt(() => map.listerFilthInHomeArea.FilthInHomeArea.Count));
            w.Prop("buildings_to_repair", SafeInt(() => map.listerBuildingsRepairable.RepairableBuildings(Faction.OfPlayer).Count));
            w.Prop("blueprints_waiting", SafeInt(() => map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Count));
            w.Prop("construction_frames", SafeInt(() => map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame).Count));
            var des = new SortedDictionary<string, int>();
            foreach (Designation d in map.designationManager.AllDesignations) { int n; des.TryGetValue(d.def.defName, out n); des[d.def.defName] = n + 1; }
            w.Name("designations").BeginObject(); foreach (var kv in des) w.Prop(kv.Key, kv.Value); w.EndObject();
            w.EndObject();

            // spoilage of food the player can see
            yield return true;
            int perishable = 0, soon = 0, rotten = 0; step = 0;
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree).ToList())
            {
                if (++step % 300 == 0) yield return true;
                if (!t.Spawned || (Fair && t.Position.Fogged(map))) continue;
                CompRottable rot = t.TryGetComp<CompRottable>(); if (rot == null) continue;
                perishable++;
                if (rot.Stage != RotStage.Fresh) rotten++;
                else if (rot.TicksUntilRotAtCurrentTemp < 2 * GenDate.TicksPerDay) soon++;
            }
            w.Name("spoilage").BeginObject().Prop("perishable_stacks", perishable).Prop("rotting_within_2_days", soon).Prop("already_rotting", rotten).EndObject();
            done(w.EndObject().ToString());
        }
    }
}
