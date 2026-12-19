using System;
using System.Collections.Generic;
using System.Linq;
using RimBridge.Core;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBridge
{
    /// <summary>Multi-map overview and the world map. Only what the player can see in the UI.</summary>
    public static partial class Collectors
    {
        private const int MaxWorldObjects = 60;

        // ---- every loaded map (home, quest sites, temporary maps) ------------------------
        public static string Maps()
        {
            var w = new JsonWriter().BeginArray();
            Map primary = PrimaryMap();
            foreach (Map m in Find.Maps)
            {
                int hostiles = 0;
                foreach (Pawn p in m.mapPawns.AllPawnsSpawned)
                    if (!p.Dead && !p.Downed && p.HostileTo(Faction.OfPlayer) && !PawnHidden(p, m)) hostiles++;
                w.BeginObject().Prop("id", m.uniqueID)
                 .Prop("label", m.Parent != null ? Clean(m.Parent.LabelCap) : null)
                 .Prop("is_primary", m == primary).Prop("is_camera_map", m == Find.CurrentMap)
                 .Prop("is_player_home", m.IsPlayerHome).Prop("is_temporary", m.IsTempIncidentMap).Prop("is_pocket", m.IsPocketMap)
                 .Prop("world_tile", m.Tile.tileId).Prop("biome", m.Biome.defName).Prop("size", m.Size.x + "x" + m.Size.z)
                 .Prop("colonists", m.mapPawns.FreeColonistsSpawned.Count(p => !p.IsSlaveOfColony)).Prop("slaves", m.mapPawns.SlavesOfColonySpawned.Count).Prop("prisoners", m.mapPawns.PrisonersOfColonySpawned.Count).Prop("hostiles_visible", hostiles);
                w.Name("colonist_names").BeginArray();
                foreach (Pawn p in m.mapPawns.FreeColonistsSpawned) if (!p.IsSlaveOfColony) w.Value(p.LabelShort);
                w.EndArray().EndObject();
            }
            return w.EndArray().ToString();
        }

        // ---- world map: settlements, caravans, sites -------------------------------------
        private static float DistanceTiles(PlanetTile a, PlanetTile b)
        {
            if (!a.Valid || !b.Valid || a.Layer != b.Layer) return -1f;
            return a.Layer.ApproxDistanceInTiles(a, b);
        }

        private static string FactionName(Faction f) { return f != null ? f.Name : null; }

        public static string WorldMap()
        {
            var w = new JsonWriter().BeginObject();
            Map primary = PrimaryMap();
            PlanetTile origin = primary != null ? primary.Tile : PlanetTile.Invalid;
            w.Prop("origin_tile", origin.Valid ? origin.tileId : -1);
            w.Prop("note", "Everything here is visible on the in-game world map. distance_tiles is the approximate distance from the home map.");

            // Settlements of other factions (the "a camp has settled nearby" information)
            var settlements = new List<Settlement>();
            foreach (Settlement s in Find.WorldObjects.Settlements)
                if (s.Faction != null && s.Faction != Faction.OfPlayer && !s.Faction.Hidden) settlements.Add(s);
            settlements = settlements.OrderBy(s => { float d = DistanceTiles(origin, s.Tile); return d < 0 ? float.MaxValue : d; }).ToList();
            w.Prop("settlements_total", settlements.Count);
            // Per-faction summary of ALL settlements (the list below only shows the nearest ones).
            Func<Settlement, float> dist = s => { float d = DistanceTiles(origin, s.Tile); return d < 0 ? float.MaxValue : d; };
            w.Name("settlements_by_faction").BeginArray();
            foreach (var g in settlements.GroupBy(s => s.Faction).OrderBy(g => g.Min(dist)))
            {
                float nearest = g.Min(dist);
                w.BeginObject().Prop("faction", g.Key.Name).Prop("relation", g.Key.PlayerRelationKind.ToString()).Prop("hostile", g.Key.HostileTo(Faction.OfPlayer))
                 .Prop("settlements", g.Count()).Prop("nearest_distance_tiles", nearest == float.MaxValue ? -1.0 : Math.Round(nearest, 1)).EndObject();
            }
            w.EndArray();
            w.Name("settlements").BeginArray();
            foreach (Settlement s in settlements.Take(MaxWorldObjects))
            {
                Faction f = s.Faction;
                w.BeginObject().Prop("name", Clean(s.Name ?? s.LabelCap)).Prop("faction", f.Name).Prop("faction_def", f.def.defName)
                 .Prop("relation", f.PlayerRelationKind.ToString()).Prop("hostile", f.HostileTo(Faction.OfPlayer))
                 .Prop("tile", s.Tile.tileId).Prop("distance_tiles", Math.Round(DistanceTiles(origin, s.Tile), 1))
                 .Prop("attackable", s.Attackable).Prop("visitable", s.Visitable).Prop("has_map", s.HasMap).EndObject();
            }
            w.EndArray();

            // The player's other bases
            w.Name("player_settlements").BeginArray();
            foreach (Settlement s in Find.WorldObjects.Settlements)
                if (s.Faction == Faction.OfPlayer)
                    w.BeginObject().Prop("name", Clean(s.Name ?? s.LabelCap)).Prop("tile", s.Tile.tileId)
                     .Prop("distance_tiles", Math.Round(DistanceTiles(origin, s.Tile), 1)).Prop("has_map", s.HasMap).EndObject();
            w.EndArray();

            // Caravans, shown on the world map
            w.Name("caravans").BeginArray();
            foreach (Caravan c in Find.WorldObjects.Caravans)
            {
                if (c.Faction != null && c.Faction.Hidden) continue;
                bool mine = c.IsPlayerControlled;
                w.BeginObject().Prop("name", Clean(c.LabelCap)).Prop("player_controlled", mine).Prop("faction", FactionName(c.Faction))
                 .Prop("tile", c.Tile.tileId).Prop("distance_tiles", Math.Round(DistanceTiles(origin, c.Tile), 1));
                if (mine)
                {
                    w.Prop("moving", c.pather != null && c.pather.Moving);
                    if (c.pather != null && c.pather.Moving) w.Prop("destination_tile", c.pather.Destination.tileId);
                    w.Name("pawns").BeginArray();
                    foreach (Pawn p in c.PawnsListForReading) w.Value(p.LabelShort);
                    w.EndArray();
                }
                else w.Prop("pawn_count", c.PawnsListForReading.Count);
                w.EndObject();
            }
            w.EndArray();

            // Sites (quest locations, outposts, ancient complexes...) as drawn on the world map
            w.Name("sites").BeginArray();
            foreach (Site s in Find.WorldObjects.Sites)
            {
                if (s.Faction != null && s.Faction.Hidden) continue;
                w.BeginObject().Prop("label", Clean(s.LabelCap)).Prop("faction", FactionName(s.Faction))
                 .Prop("tile", s.Tile.tileId).Prop("distance_tiles", Math.Round(DistanceTiles(origin, s.Tile), 1))
                 .Prop("has_map", s.HasMap).EndObject();
            }
            w.EndArray();
            return w.EndObject().ToString();
        }
    }
}
