using System.Linq;

namespace PobOverlay
{
    static partial class Tests
    {
        static void TestShopping()
        {
            Compared Offer(string name, double score, string price) => new Compared {
                Text = name, Name = name, Title = name, Base = "Ruby Ring", Rarity = "RARE", Price = price, Currency = "exalted", WeightKey = "A",
                Positions = { new OfferPosition { Score = score, Safe = true, Slot = "Ring 1" } }
            };
            var safe = new { from = 75, to = 75, toCap = 75 };
            var ok = new MarketResult { Change = Json.Read(Json.Write(new { resists = new { fire = safe, cold = safe, lightning = safe, chaos = safe } })) };
            var lost = new MarketResult { Change = Json.Read(Json.Write(new { resists = new { fire = new { from = 75, to = 50, toCap = 75 }, cold = safe, lightning = safe, chaos = safe } })) };
            var ads = new[] { ok, lost, new MarketResult { Change = Json.Read("{}") } };
            Ok(MarketResult.Filter(ads, true).Single() == ok, "market filtra pérdidas y datos incompletos");
            Ok(MarketResult.Filter(ads, false).Count() == 3, "market recupera todos los anuncios sin nueva búsqueda");
            var a = Offer("A", 8, "4");
            var b = Offer("B", 12, "18");
            var c = Offer("C", 15, "50");
            var list = new[] { a, b, c };
            var top = Shopping.Rank(list, "A", "exalted", "20", false, false, out var excluded);
            Ok(top.Count == 2 && top.First().Item == b && excluded["sobre el tope"] == 1, "mayor mejora dentro del presupuesto");
            Ok(Shopping.Rank(list, "A", "exalted", "20", true, false, out _).First().Item == a, "mejora por moneda");
            Ok(Shopping.Rank(list, "A", "", "", true, false, out _).Count == 0, "no divide sin moneda");
            Ok(Shopping.Rank(list, "A", "", "20", false, false, out _).Count == 0, "tope exige moneda");
            Ok(Shopping.Rank(list, "A", "exalted", "0", false, false, out _).Count == 0, "tope inválido");
            Ok(Shopping.Rank(list, "B", "exalted", "", false, false, out _).Count == 0, "no mezcla mediciones");
            Ok(Shopping.Rank(list, "A", "chaos", "", false, false, out _).Count == 0, "filtra moneda");
            Ok(Shopping.Rank(list, "A", "exalted", "4", false, false, out _).Count == 1, "tope inclusive");
            Ok(Shopping.Total(new[] {a,b}, "exalted", "20").Contains("22 exalted · supera"), "costo combinado excedido");
            c.Currency = "chaos";
            Ok(Shopping.Total(list, "exalted", "20") == "22 exalted + 50 chaos", "subtotales sin conversión");
            c.Price = "";
            Ok(Shopping.Total(list, "", "").Contains("incompleto"), "precio faltante");
            Ok(Shopping.Amount("1,25") == 1.25m && Shopping.Amount("0.5") == .5m, "decimales");
            Ok(new[] {"0", "-1", "NaN", "1e8", "Infinity", "1,2.3"}.All(x => Shopping.Amount(x) == null), "precios inválidos");
            var normal = new { from = 75, to = 75, fromCap = 75, toCap = 75 };
            OfferPosition Position(int from, int to) => OfferPosition.Read(Json.Read(Json.Write(new {
                score = 12, slot = "Ring 1", resists = new { cold = normal, chaos = normal, lightning = normal,
                    fire = new { from, to, fromCap = 75, toCap = 75 } }
            })));
            Ok(Position(65,70).Safe && Position(75,75).Safe, "no castiga una mejora parcial ni perder excedente");
            Ok(!Position(75,70).Safe && !Position(65,60).Safe, "detecta caída con o sin máximo");
            Ok(!OfferPosition.Read(Json.Read("{}")).Safe, "no recomienda datos incompletos con protección");
            b.Positions[0] = Position(75,65);
            Ok(Shopping.Rank(list, "A", "exalted", "", false, true, out _).Single().Item == a, "protección excluye pérdida");
            Ok(b.SelectPosition(true) == null, "sin ranura protegida no hay búsqueda sugerida");
            b.Positions.Add(new OfferPosition { Slot = "Ring 2", Safe = true, Score = 9 });
            Ok(b.SelectPosition(true).Slot == "Ring 2" && b.SelectPosition(false).Slot == "Ring 1", "misma posición para ficha y búsqueda");
            var alternative = Shopping.Rank(list, "A", "exalted", "", false, true, out _).First();
            Ok(alternative.Item == b && alternative.Position.Slot == "Ring 2", "elige posición segura alternativa");
            Ok(Shopping.Rank(list, "A", "exalted", "", false, false, out _).First().Position.Slot == "Ring 1", "sin protección elige mejor puntaje");
            a.Positions[0].Score = 0;
            Ok(Shopping.Rank(list, "A", "exalted", "", false, false, out _).Count == 1, "excluye mejoras nulas");
        }
    }
}
