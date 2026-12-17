using System;
using System.Collections.Generic;
using System.Linq;
using RimBridge.Core;
using RimWorld;
using Verse;

namespace RimBridge
{
    public static partial class Collectors
    {
        // ---- power -----------------------------------------------------------------
        private static string GeneratorKind(CompPowerPlant plant)
        {
            if (plant is CompPowerPlantSolar) return "solar";
            if (plant is CompPowerPlantWind) return "wind";
            if (plant is CompPowerPlantWater) return "water";
            if (plant is CompPowerPlantSteam) return "geothermal";
            string n = plant.parent.def.defName.ToLowerInvariant();
            if (n.Contains("fuel") || n.Contains("chemfuel")) return "chemfuel";
            if (n.Contains("wood")) return "wood";
            return "other";
        }

        public static string Power(Map map)
        {
            var w = new JsonWriter().BeginObject();
            if (map == null) return w.EndObject().ToString();

            double totalGen = 0, totalUse = 0, stored = 0, capacity = 0;
            int unpowered = 0;
            var gens = new JsonWriter().BeginArray();
            var byKind = new SortedDictionary<string, double>();
            var batteries = new JsonWriter().BeginArray();
            var nets = new JsonWriter().BeginArray();

            foreach (PowerNet net in map.powerNetManager.AllNetsListForReading)
            {
                double netGen = 0, netUse = 0, netStored = 0;
                foreach (CompPowerTrader t in net.powerComps)
                {
                    var plant = t as CompPowerPlant;
                    if (plant != null)
                    {
                        double outW = Math.Max(0f, plant.PowerOutput);
                        double maxW = -plant.Props.PowerConsumption;
                        netGen += outW; totalGen += outW;
                        string kind = GeneratorKind(plant);
                        double acc; byKind.TryGetValue(kind, out acc); byKind[kind] = acc + outW;
                        gens.BeginObject().Prop("building", plant.parent.def.defName).Prop("kind", kind)
                            .Prop("output_w", Math.Round(outW)).Prop("max_output_w", Math.Round(maxW))
                            .Prop("working", plant.PowerOn).EndObject();
                    }
                    else
                    {
                        double use = Math.Max(0f, -t.PowerOutput);
                        netUse += use; totalUse += use;
                        if (!t.PowerOn && t.parent.def.building != null) unpowered++;
                    }
                }
                foreach (CompPowerBattery b in net.batteryComps)
                {
                    double cap = b.Props.storedEnergyMax;
                    netStored += b.StoredEnergy; stored += b.StoredEnergy; capacity += cap;
                    batteries.BeginObject().Prop("building", b.parent.def.defName).Prop("stored_wd", Math.Round(b.StoredEnergy, 1))
                        .Prop("capacity_wd", Math.Round(cap)).Prop("pct", Math.Round(b.StoredEnergyPct, 3)).EndObject();
                }
                nets.BeginObject().Prop("generators", net.powerComps.Count(c => c is CompPowerPlant)).Prop("consumers", net.powerComps.Count(c => !(c is CompPowerPlant)))
                    .Prop("batteries", net.batteryComps.Count).Prop("generation_w", Math.Round(netGen)).Prop("consumption_w", Math.Round(netUse))
                    .Prop("net_w", Math.Round(netGen - netUse)).Prop("stored_wd", Math.Round(netStored, 1)).Prop("has_active_source", net.HasActivePowerSource).EndObject();
            }
            w.Prop("generation_w", Math.Round(totalGen)).Prop("consumption_w", Math.Round(totalUse))
             .Prop("net_w", Math.Round(totalGen - totalUse)).Prop("battery_stored_wd", Math.Round(stored, 1))
             .Prop("battery_capacity_wd", Math.Round(capacity)).Prop("unpowered_consumers", unpowered);
            w.Name("generation_by_kind_w").BeginObject(); foreach (var kv in byKind) w.Prop(kv.Key, Math.Round(kv.Value)); w.EndObject();
            w.Name("generators").Raw(gens.EndArray().ToString());
            w.Name("batteries").Raw(batteries.EndArray().ToString());
            w.Name("nets").Raw(nets.EndArray().ToString());
            // solar flare / eclipse etc. affect output; report conditions the player sees
            w.Name("conditions").BeginArray();
            foreach (GameCondition gc in map.gameConditionManager.ActiveConditions) w.Value(gc.def.defName);
            w.EndArray();
            return w.EndObject().ToString();
        }

        // ---- farms -----------------------------------------------------------------
        public static string Farms(Map map)
        {
            var w = new JsonWriter().BeginObject();
            if (map == null) return w.EndObject().ToString();

            w.Name("growing_zones").BeginArray();
            foreach (Zone z in map.zoneManager.AllZones)
            {
                var gz = z as Zone_Growing;
                if (gz == null) continue;
                ThingDef crop = gz.GetPlantDefToGrow();
                int total; float avgAge; int oldest; float avgGrowth; float maxGrowth;
                gz.ContentsStatistics(out total, out avgAge, out oldest, out avgGrowth, out maxGrowth);
                double fert = gz.cells.Count == 0 ? 0 : gz.cells.Average(c => (double)map.fertilityGrid.FertilityAt(c));
                w.BeginObject().Prop("name", z.label).Prop("crop", crop != null ? crop.defName : null)
                 .Prop("crop_label", crop != null ? Clean(crop.label) : null)
                 .Prop("cells", gz.cells.Count).Prop("avg_fertility", Math.Round(fert, 2))
                 .Prop("allow_sow", gz.allowSow).Prop("allow_cut", gz.allowCut)
                 .Prop("plants", total).Prop("avg_growth_pct", Math.Round(avgGrowth, 3)).Prop("max_growth_pct", Math.Round(maxGrowth, 3));
                if (crop != null && crop.plant != null)
                    w.Prop("grow_days", Math.Round(crop.plant.growDays, 1))
                     .Prop("yield_item", crop.plant.harvestedThingDef != null ? crop.plant.harvestedThingDef.defName : null)
                     .Prop("yield_count", Math.Round(crop.plant.harvestYield, 1));
                w.EndObject();
            }
            w.EndArray();

            w.Name("hydroponics").BeginArray();
            foreach (Thing t in map.listerThings.AllThings)
            {
                var pg = t as Building_PlantGrower;
                if (pg == null) continue;
                ThingDef crop = pg.GetPlantDefToGrow();
                w.BeginObject().Prop("building", t.def.defName).Prop("crop", crop != null ? crop.defName : null)
                 .Prop("plants", pg.PlantsOnMe.Count()).EndObject();
            }
            w.EndArray();

            w.Name("crop_counts").BeginObject();
            var counts = new SortedDictionary<string, int>();
            foreach (Zone z in map.zoneManager.AllZones)
            {
                var gz = z as Zone_Growing; if (gz == null) continue;
                var c = gz.GetPlantDefToGrow(); if (c == null) continue;
                int n; counts.TryGetValue(c.defName, out n); counts[c.defName] = n + gz.cells.Count;
            }
            foreach (var kv in counts) w.Prop(kv.Key, kv.Value);
            w.EndObject();
            return w.EndObject().ToString();
        }

        // ---- buildings / zones / research ------------------------------------------
        public static string Infrastructure(Map map)
        {
            var w = new JsonWriter().BeginObject();
            if (map != null)
            {
                var b = new Dictionary<string, int>();
                foreach (Building bl in map.listerBuildings.allBuildingsColonist)
                { int n; b.TryGetValue(bl.def.defName, out n); b[bl.def.defName] = n + 1; }
                w.Name("buildings").BeginObject();
                foreach (var kv in b.OrderByDescending(k => k.Value).ThenBy(k => k.Key).Take(80)) w.Prop(kv.Key, kv.Value);
                w.EndObject();
                w.Prop("beds", map.listerBuildings.allBuildingsColonist.OfType<Building_Bed>().Count());
                w.Prop("turrets", map.listerBuildings.allBuildingsColonist.Count(x => x.def.building != null && x.def.building.IsTurret));

                w.Name("zones").BeginArray();
                foreach (Zone z in map.zoneManager.AllZones)
                    w.BeginObject().Prop("type", z.GetType().Name).Prop("name", z.label).Prop("cells", z.cells.Count).EndObject();
                w.EndArray();
                w.Prop("rooms", map.regionGrid.AllRooms.Count(r => !r.TouchesMapEdge && !r.IsDoorway && r.CellCount > 0 && !RoomHidden(r, map)));
            }
            var rm = Find.ResearchManager;
            var cur = rm.GetProject();
            w.Name("research").BeginObject();
            w.Prop("current", cur != null ? cur.defName : null).Prop("current_label", cur != null ? Clean(cur.label) : null);
            if (cur != null) w.Prop("progress_pct", Math.Round(rm.GetProgress(cur) / Math.Max(1f, cur.CostApparent), 3)).Prop("cost", Math.Round(cur.CostApparent));
            int done = 0, total = 0;
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading) { total++; if (p.IsFinished) done++; }
            w.Prop("finished", done).Prop("total", total);
            w.Name("available_now").BeginArray();
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(p => !p.IsFinished && p.CanStartNow).Take(25)) w.Value(p.defName);
            w.EndArray();
            w.Name("available").BeginArray();
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(p => !p.IsFinished && p.CanStartNow).Take(25))
            {
                ResearchProjectDef rp = p;
                w.BeginObject().Prop("def", rp.defName).Prop("label", Clean(rp.label)).Prop("cost", Math.Round(rp.CostApparent)).Prop("tech_level", rp.techLevel.ToString()).EndObject();
            }
            w.EndArray();
            w.Name("finished_projects").BeginArray();
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(p => p.IsFinished).OrderBy(p => p.label).Take(400))
                w.Value(Clean(p.label));
            w.EndArray().EndObject();
            return w.EndObject().ToString();
        }

        // ---- animals, prisoners, slaves -------------------------------------------
        public static string Animals(Map map)
        {
            var w = new JsonWriter().BeginObject();
            if (map == null) return w.EndObject().ToString();
            var species = new SortedDictionary<string, int>();
            foreach (Pawn a in map.mapPawns.SpawnedColonyAnimals) { int n; species.TryGetValue(a.kindDef.defName, out n); species[a.kindDef.defName] = n + 1; }
            w.Name("colony_animals").BeginObject(); foreach (var kv in species) w.Prop(kv.Key, kv.Value); w.EndObject();
            w.Name("prisoners").BeginArray();
            foreach (Pawn p in map.mapPawns.PrisonersOfColonySpawned)
                w.BeginObject().Prop("name", p.LabelShort).Prop("health_pct", Math.Round(p.health.summaryHealth.SummaryHealthPercent, 2))
                 .Prop("mode", p.guest != null ? p.guest.ExclusiveInteractionMode.defName : null).EndObject();
            w.EndArray();
            w.Name("slaves").BeginArray();
            foreach (Pawn p in map.mapPawns.SlavesOfColonySpawned) w.Value(p.LabelShort);
            w.EndArray();
            w.Name("training").Raw(AnimalTraining(map));
            return w.EndObject().ToString();
        }
    }
}
