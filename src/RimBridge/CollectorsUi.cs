using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimBridge.Core;
using RimWorld;
using Verse;

namespace RimBridge
{
    /// <summary>Things the player reads in the game UI: alerts, message log, trade window, mood thoughts.</summary>
    public static partial class Collectors
    {
        private static string Cap(string s, int max) { return s != null && s.Length > max ? s.Substring(0, max) + "..." : s; }

        // ---- mood thoughts: the buffs/debuffs list on the colonist's Needs tab -------------------
        public static void WriteMoodThoughts(JsonWriter w, Pawn p)
        {
            // Built apart and every thought isolated: a failing modded thought drops itself, never the colonist or the section.
            var arr = new JsonWriter().BeginArray();
            if (p.needs != null && p.needs.mood != null && p.needs.mood.thoughts != null)
            {
                var th = p.needs.mood.thoughts;
                var groups = new List<Thought>();
                th.GetDistinctMoodThoughtGroups(groups);
                var members = new List<Thought>();
                foreach (Thought g in groups)
                {
                    Thought group = g;
                    arr.Item(a =>
                    {
                        members.Clear();
                        th.GetMoodThoughts(group, members);
                        string thoughtLabel = Clean(group.LabelCap);
                        if (string.IsNullOrEmpty(thoughtLabel)) thoughtLabel = group.def.defName;      // some thoughts have no display label
                        a.BeginObject().Prop("label", thoughtLabel).Prop("mood_offset", Math.Round(th.MoodOffsetOfGroup(group), 1))
                         .Prop("count", members.Count).EndObject();
                    });
                }
            }
            w.Name("mood_thoughts").Raw(arr.EndArray().ToString());
        }

        // ---- alerts: the red/yellow list on the right of the screen ---------------------------
        private static FieldInfo activeAlertsField;

        public static string Alerts()
        {
            var w = new JsonWriter().BeginArray();
            var root = Find.UIRoot as UIRoot_Play;
            if (root != null && root.alerts != null)
            {
                if (activeAlertsField == null)
                    activeAlertsField = typeof(AlertsReadout).GetField("activeAlerts", BindingFlags.Instance | BindingFlags.NonPublic);
                if (activeAlertsField == null) throw new InvalidOperationException("AlertsReadout.activeAlerts not found: the game changed, alerts unavailable");
                var list = activeAlertsField.GetValue(root.alerts) as List<Alert>;
                if (list == null) throw new InvalidOperationException("AlertsReadout.activeAlerts has an unexpected type");
                if (list != null)
                    foreach (Alert a in list)
                    {
                        Alert alert = a;
                        w.Item(x => x.BeginObject().Prop("label", Clean(alert.GetLabel())).Prop("priority", alert.Priority.ToString())
                            .Prop("explanation", Cap(Clean(alert.GetExplanation().ToString()), 500)).EndObject());
                    }
            }
            return w.EndArray().ToString();
        }

        // ---- message log: letters and messages the player has received ----------------------------
        // Building a tooltip can be costly, and archived entries never change: cache the rendered text per entry.
        private static readonly Dictionary<IArchivable, string[]> logCache = new Dictionary<IArchivable, string[]>();

        public static void ClearMessageLogCache() { logCache.Clear(); }

        public static string MessageLog()
        {
            var w = new JsonWriter().BeginArray();
            var all = Find.Archive.ArchivablesListForReading;
            if (logCache.Count > 200) logCache.Clear();
            for (int i = Math.Max(0, all.Count - 40); i < all.Count; i++)
            {
                IArchivable a = all[i];
                w.Item(x =>
                {
                    string[] c;
                    if (!logCache.TryGetValue(a, out c))
                        logCache[a] = c = new[] { Clean(a.ArchivedLabel), Cap(Clean(a.ArchivedTooltip), 600) };
                    x.BeginObject().Prop("tick", a.CreatedTicksGame).Prop("label", c[0]).Prop("text", c[1]).EndObject();
                });
            }
            return w.EndArray().ToString();
        }

        // ---- trade: the open trade window, plus traders the player can currently contact -----------
        public static string Trade(Map map)
        {
            var w = new JsonWriter().BeginObject();
            bool open = TradeSession.Active && TradeSession.deal != null;
            w.Prop("window_open", open);
            w.Prop("note", "Offers are only known to the player while a trade window is open. Open one to see prices.");
            if (open)
            {
                ITrader t = TradeSession.trader;
                w.Name("trader").BeginObject().Prop("name", Clean(t.TraderName)).Prop("kind", t.TraderKind != null ? Clean(t.TraderKind.label) : null)
                 .Prop("faction", t.Faction != null ? t.Faction.Name : null)
                 .Prop("negotiator", TradeSession.playerNegotiator != null ? TradeSession.playerNegotiator.LabelShort : null)
                 .Prop("gift_mode", TradeSession.giftMode).EndObject();
                var buy = new List<Tradeable>(); var sell = new List<Tradeable>();
                foreach (Tradeable tr in TradeSession.deal.AllTradeables)
                {
                    if (tr.IsCurrency) continue;
                    if (tr.CountHeldBy(Transactor.Trader) > 0) buy.Add(tr);
                    if (tr.CountHeldBy(Transactor.Colony) > 0 && tr.TraderWillTrade) sell.Add(tr);
                }
                w.Prop("currency", TradeSession.deal.CurrencyTradeable != null ? Clean(TradeSession.deal.CurrencyTradeable.Label) : null);
                w.Prop("trader_currency_amount", TradeSession.deal.CurrencyTradeable != null ? TradeSession.deal.CurrencyTradeable.CountHeldBy(Transactor.Trader) : 0);
                w.Name("player_can_buy").BeginArray();
                foreach (Tradeable tr in buy.Take(300)) WriteTradeable(w, tr, Transactor.Trader, TradeAction.PlayerBuys);
                w.EndArray();
                w.Name("player_can_sell").BeginArray();
                foreach (Tradeable tr in sell.Take(300)) WriteTradeable(w, tr, Transactor.Colony, TradeAction.PlayerSells);
                w.EndArray();
            }
            // Traders on the map that the player can see in the comms console / on screen
            w.Name("orbital_traders").BeginArray();
            if (map != null)
                foreach (PassingShip ship in map.passingShipManager.passingShips)
                {
                    var ts = ship as TradeShip;
                    if (ts != null && ts.CanTradeNow)
                        w.BeginObject().Prop("name", Clean(ts.FullTitle)).Prop("faction", ts.Faction != null ? ts.Faction.Name : null).EndObject();
                }
            w.EndArray();
            return w.EndObject().ToString();
        }

        private static void WriteTradeable(JsonWriter w, Tradeable tr, Transactor holder, TradeAction action)
        {
            w.Item(x => x.BeginObject().Prop("item", tr.ThingDef != null ? tr.ThingDef.defName : null).Prop("label", Clean(tr.Label))
                 .Prop("count", tr.CountHeldBy(holder)).Prop("price_each", Math.Round(tr.GetPriceFor(action), 1)).EndObject());
        }
    }
}
