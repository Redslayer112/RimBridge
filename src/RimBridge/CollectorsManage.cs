using System;
using System.Collections.Generic;
using System.Linq;
using RimBridge.Core;
using RimWorld;
using Verse;

namespace RimBridge
{
    /// <summary>
    /// Management data the player sees in the game's Assign tab, on workbenches (bills) and on animals (training).
    /// Everything here is visible to the player in the UI, so it is the same in fair mode and with fair mode off.
    /// </summary>
    public static partial class Collectors
    {
        private static string Label(Policy p) { return p == null ? null : Clean(p.label); }

        // ---- Assign tab: policies, areas and who uses what ---------------------------
        public static string Assignments(Map map)
        {
            var w = new JsonWriter().BeginObject();
            var game = Current.Game;
            var users = new Dictionary<string, int>();
            Action<string, string> count = (kind, name) => { if (name == null) return; string k = kind + "\u0001" + name; int n; users.TryGetValue(k, out n); users[k] = n + 1; };

            // colonists first, so the policy lists can report how many colonists use each policy
            var rows = new List<Action<JsonWriter>>();
            foreach (Pawn p in AllPeople().Where(x => !x.IsPrisonerOfColony))        // colonists and slaves have policies and areas; prisoners are confined
            {
                Pawn pawn = p;
                string kind = pawn.IsSlaveOfColony ? "slave" : "colonist";
                string outfit = SafeString(() => Label(pawn.outfits != null ? pawn.outfits.CurrentApparelPolicy : null));
                string drug = SafeString(() => Label(pawn.drugs != null ? pawn.drugs.CurrentPolicy : null));
                string food = SafeString(() => Label(pawn.foodRestriction != null ? pawn.foodRestriction.CurrentFoodPolicy : null));
                string reading = SafeString(() => Label(pawn.reading != null ? pawn.reading.CurrentPolicy : null));
                string area = SafeString(() => { Area a = pawn.playerSettings != null ? pawn.playerSettings.AreaRestrictionInPawnCurrentMap : null; return a != null ? Clean(a.Label) : "Unrestricted"; });
                string hostility = SafeString(() => pawn.playerSettings != null ? pawn.playerSettings.hostilityResponse.ToString() : null);
                count("outfit", outfit); count("drug", drug); count("food", food); count("reading", reading);
                rows.Add(x => x.BeginObject().Prop("name", pawn.LabelShort).Prop("kind", kind).Prop("outfit", outfit).Prop("drug_policy", drug).Prop("food_policy", food)
                               .Prop("reading_policy", reading).Prop("allowed_area", area).Prop("hostility_response", hostility).EndObject());
            }

            Action<string, string, IEnumerable<Policy>> list = (field, kind, items) =>
            {
                w.Name(field).BeginArray();
                foreach (Policy pol in items)
                {
                    string name = Label(pol); int n; users.TryGetValue(kind + "\u0001" + name, out n);
                    w.BeginObject().Prop("name", name).Prop("colonists", n).EndObject();
                }
                w.EndArray();
            };
            list("outfits", "outfit", game.outfitDatabase.AllOutfits.Cast<Policy>());
            list("drug_policies", "drug", game.drugPolicyDatabase.AllPolicies.Cast<Policy>());
            list("food_policies", "food", game.foodRestrictionDatabase.AllFoodRestrictions.Cast<Policy>());
            list("reading_policies", "reading", game.readingPolicyDatabase.AllReadingPolicies.Cast<Policy>());

            w.Name("areas").BeginArray();
            if (map != null)
                foreach (Area a in map.areaManager.AllAreas)
                    w.BeginObject().Prop("name", Clean(a.Label)).Prop("cells", a.TrueCount).EndObject();
            w.EndArray();

            w.Name("colonists").BeginArray();
            foreach (var r in rows) r(w);
            w.EndArray();
            return w.EndObject().ToString();
        }

        // ---- bills on workbenches ---------------------------------------------------
        public static string Bills(Map map)
        {
            var w = new JsonWriter().BeginObject();
            int total = 0;
            w.Name("workbenches").BeginArray();
            if (map != null)
                foreach (Building b in map.listerBuildings.allBuildingsColonist)
                {
                    var giver = b as IBillGiver;
                    if (giver == null || giver.BillStack == null || giver.BillStack.Count == 0) continue;
                    Building bench = b; IBillGiver g = giver;
                    w.Item(x =>
                    {
                        x.BeginObject().Prop("bench", Clean(bench.LabelCap)).Prop("def", bench.def.defName);
                        x.Prop("powered", SafeBool(() => bench.GetComp<CompPowerTrader>() == null || bench.GetComp<CompPowerTrader>().PowerOn));
                        x.Name("bills").BeginArray();
                        foreach (Bill bill in g.BillStack.Bills)
                        {
                            Bill bl = bill; var prod = bill as Bill_Production;
                            x.BeginObject().Prop("recipe", Clean(bl.recipe != null ? bl.recipe.label : bl.Label)).Prop("label", Clean(bl.Label)).Prop("suspended", bl.suspended);
                            if (prod != null)
                            {
                                string mode = prod.repeatMode != null ? prod.repeatMode.defName : null;
                                x.Prop("repeat_mode", mode);
                                if (mode == "RepeatCount") x.Prop("remaining", prod.repeatCount);
                                if (mode == "TargetCount") x.Prop("target", prod.targetCount);
                                x.Prop("paused", prod.paused).Prop("pause_when_satisfied", prod.pauseWhenSatisfied);
                                if (prod.pauseWhenSatisfied) x.Prop("unpause_below", prod.unpauseWhenYouHave);
                            }
                            if (bl.ingredientSearchRadius < 999f) x.Prop("ingredient_radius", Math.Round(bl.ingredientSearchRadius));
                            x.Prop("skill_min", bl.allowedSkillRange.min).Prop("skill_max", bl.allowedSkillRange.max)
                             .Prop("should_do_now", SafeBool(() => bl.ShouldDoNow())).EndObject();
                            total++;
                        }
                        x.EndArray().EndObject();
                    }, null);
                }
            w.EndArray().Prop("total_bills", total);
            return w.EndObject().ToString();
        }

        // ---- animal training and assignments ---------------------------------------------
        public static string AnimalTraining(Map map)
        {
            var w = new JsonWriter().BeginArray();
            if (map == null) return w.EndArray().ToString();
            var order = TrainableUtility.TrainableDefsInListOrder;
            foreach (Pawn a in map.mapPawns.SpawnedColonyAnimals.Take(80))
            {
                Pawn animal = a;
                w.Item(x =>
                {
                    x.BeginObject().Prop("name", animal.LabelShort).Prop("kind", animal.kindDef.defName).Prop("life_stage", SafeString(() => animal.ageTracker.CurLifeStage.defName));
                    x.Prop("master", animal.playerSettings != null && animal.playerSettings.Master != null ? animal.playerSettings.Master.LabelShort : null);
                    x.Prop("allowed_area", SafeString(() => { Area ar = animal.playerSettings != null ? animal.playerSettings.AreaRestrictionInPawnCurrentMap : null; return ar != null ? Clean(ar.Label) : "Unrestricted"; }));
                    x.Name("learned").BeginArray();
                    if (animal.training != null)
                        foreach (TrainableDef td in order)
                        { TrainableDef t = td; if (SafeBool(() => animal.training.HasLearned(t))) x.Value(t.defName); }
                    x.EndArray();
                    x.Name("can_learn").BeginArray();
                    if (animal.training != null)
                        foreach (TrainableDef td in order)
                        { TrainableDef t = td; if (SafeBool(() => !animal.training.HasLearned(t) && animal.training.CanAssignToTrain(t).Accepted)) x.Value(t.defName); }
                    x.EndArray().EndObject();
                }, null);
            }
            return w.EndArray().ToString();
        }
    }
}
