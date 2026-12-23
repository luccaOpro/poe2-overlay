using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PobOverlay
{
    // Una oferta vive sólo en memoria. Todas sus posiciones proceden del mismo cálculo.
    class Compared
    {
        public string Text, Name, Title, Base, Rarity, League = "", Quote = "";
        public string Price = "", Currency = "chaos", WeightKey;
        public List<OfferPosition> Positions = new List<OfferPosition>();
        public OfferPosition Best => Positions[0];
        public OfferPosition SelectPosition(bool protect) => Positions.FirstOrDefault(p => !protect || p.Safe);
    }

    sealed class OfferPosition
    {
        public string Slot, Warning;
        public double Score, Dps, Ehp;
        public bool Safe;
        public static OfferPosition Read(Node result)
        {
            var warnings = new List<string>();
            bool complete = true;
            foreach (var element in new[] { ("fire", "Fuego"), ("cold", "Frío"), ("lightning", "Rayo"), ("chaos", "Caos") })
            {
                var r = result["resists"][element.Item1];
                var before = r["from"].Number;
                var after = r["to"].Number;
                var cap = r["toCap"].Number;
                if (!before.HasValue || !after.HasValue || !cap.HasValue) { complete = false; continue; }
                if (after < before)
                    warnings.Add($"{element.Item2} {before:0.#}→{after:0.#}% (máx. {cap:0.#}%)");
            }
            if (!complete) warnings.Add("Resistencias sin verificar");
            return new OfferPosition {
                Slot = result["slot"].Text, Score = result["score"].Number ?? 0,
                Dps = result["dpsPct"].Number ?? 0, Ehp = result["ehpPct"].Number ?? 0,
                Safe = warnings.Count == 0, Warning = string.Join(" · ", warnings)
            };
        }
    }

    static class Shopping
    {
        // PoB computes every placement independently, including complete sets.
        public static List<Node> OrderComparison(Node result, bool protect)
        {
            if (result["equippedIn"].Exists) return new List<Node>();
            return result["results"].Where(x => !x["equipped"].True && x["score"].Number.HasValue)
                .OrderByDescending(x => !protect || OfferPosition.Read(x).Safe)
                .ThenByDescending(x => x["score"].Number.Value).ToList();
        }

        public static decimal? Amount(string text)
        {
            if (decimal.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var n) && n > 0 && n <= decimal.MaxValue / 3) return n;
            return null;
        }

        public static string Total(IEnumerable<Compared> pieces, string currency, string budget)
        {
            var items = pieces.ToList();
            var totals = items.Where(x => Amount(x.Price).HasValue).GroupBy(x => x.Currency)
                .Select(g => (Currency: g.Key, Total: g.Sum(x => Amount(x.Price).Value))).ToList();
            string text = string.Join(" + ", totals.Select(t => $"{t.Total:G29} {t.Currency}"));
            if (items.Any(x => !Amount(x.Price).HasValue))
                return text == "" ? "Faltan precios" : text + " · costo incompleto";
            if (totals.Count == 1 && currency == totals[0].Currency && Amount(budget) is decimal max)
                text += totals[0].Total > max ? " · supera el tope" : " · dentro del tope";
            return text;
        }

        public sealed class Pick
        {
            public Compared Item;
            public OfferPosition Position;
            public double Value => Position.Score / (double)Amount(Item.Price).Value;
        }

        public static List<Pick> Rank(IEnumerable<Compared> history, string key, string currency, string budget,
            bool efficient, bool protect, out Dictionary<string,int> excluded)
        {
            excluded = new Dictionary<string,int>();
            var picks = new List<Pick>();
            var limit = Amount(budget);
            foreach (var h in history)
            {
                var price = Amount(h.Price);
                var position = h.SelectPosition(protect);
                string reason = null;
                if (h.WeightKey != key) reason = "pendientes de recalcular";
                else if (!price.HasValue) reason = "sin precio válido";
                else if (!string.IsNullOrWhiteSpace(budget) && !limit.HasValue) reason = "tope inválido";
                else if (currency == "" && (efficient || limit.HasValue)) reason = "elegí moneda";
                else if (currency != "" && currency != h.Currency) reason = "otra moneda";
                else if (price > limit) reason = "sobre el tope";
                else if (position == null) reason = "resistencias";
                else if (position.Score <= 0) reason = "sin mejora";
                if (reason == null) picks.Add(new Pick { Item = h, Position = position });
                else excluded[reason] = excluded.TryGetValue(reason, out var count) ? count + 1 : 1;
            }
            return picks.OrderByDescending(x => efficient ? x.Value : x.Position.Score)
                .ThenByDescending(x => x.Position.Ehp).ThenBy(x => x.Item.Name, StringComparer.Ordinal).ToList();
        }
    }
}
