using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PobOverlay
{
    sealed class MarketItem
    {
        public string Name, Base, Rarity, Text;
        public ListingPrice Price;

        static string Plain(string s) => Regex.Replace(s, @"\[(?:[^\]|]+\|)?([^\]]+)\]", "$1").Trim();

        public static MarketItem Parse(Node row)
        {
            var item = row["item"];
            var cost = row["listing"]["price"];
            var coin = cost["currency"].Text;
            var amount = cost["amount"].Number;
            if (!(amount > 0) || coin == "" || (item["identified"].Exists && !item["identified"].True)) return null;
            var rarity = item["rarity"].Text.ToLowerInvariant();
            if (rarity == "" && item["frameType"].Exists && (uint)item["frameType"].Int < 4)
                rarity = new[] {"normal","magic","rare","unique"}[item["frameType"].Int];
            if (!new[] {"normal","magic","rare","unique"}.Contains(rarity)) return null;
            var basis = Plain(item["baseType"].Text);
            var name = Plain(item["name"].Text);
            if (basis == "" || basis.Contains("\n") || name.Contains("\n")) return null;
            var lines = new List<string> { "Rarity: " + char.ToUpperInvariant(rarity[0]) + rarity.Substring(1) };
            if (name != "" && (rarity=="rare" || rarity=="unique")) lines.Add(name);
            lines.Add(rarity=="magic" && item["typeLine"].Text!="" ? Plain(item["typeLine"].Text) : basis);
            lines.Add("--------");
            foreach (var prop in item["properties"])
                if (prop["name"].Text.StartsWith("Quality",StringComparison.OrdinalIgnoreCase))
                {
                    var quality = prop["values"].FirstOrDefault()?.FirstOrDefault()?.Text;
                    if (quality != null && Regex.IsMatch(quality, @"^\+?\d+%$")) lines.Add("Quality: "+quality);
                }
            if (item["sockets"].Count>0) lines.Add("Sockets: "+string.Join(" ",Enumerable.Repeat("S",item["sockets"].Count)));
            if (item["ilvl"].Int>0) lines.Add("Item Level: "+item["ilvl"].Int);
            int count=0;
            foreach (var key in new[]{"enchant","rune","implicit","explicit","crafted","fractured","desecrated","mutated"})
            {
                var mods=item[key+"Mods"];
                if (mods.Count==0) continue;
                lines.Add("--------");
                foreach (var mod in mods)
                {
                    var value=Plain(mod["description"].Exists ? mod["description"].Text : mod.Text);
                    if (value=="" || value.Contains("Dictionary")) return null;
                    foreach (var line in value.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                        lines.Add(line + (key=="explicit" ? "" : " ("+key+")"));
                    count++;
                }
            }
            if (count==0 && rarity!="normal") return null;
            if (item["corrupted"].True) lines.Add("--------\nCorrupted");
            return new MarketItem { Name=name==""?lines[1]:name, Base=basis, Rarity=rarity.ToUpperInvariant(),
                Text=string.Join("\n",lines), Price=new ListingPrice { Coin=coin, Amount=amount.Value } };
        }
    }

    sealed class MarketBatch
    {
        public string SearchId;
        public DateTime Until;
        public int Requested;
        public bool Reduced;
        public MarketItem[] Items;
    }

    sealed class MarketResult
    {
        public MarketItem Item;
        public Node Change;
        public double? Cost;
        public double Gain => Change["score"].Number.Value;
        public static IEnumerable<MarketResult> Filter(IEnumerable<MarketResult> results, bool protect) =>
            results.Where(x => !protect || OfferPosition.Read(x.Change).Safe);

        public static IEnumerable<MarketResult> Sort(IEnumerable<MarketResult> results,int order)
        {
            if (order==1) return results.OrderByDescending(x=>x.Gain).ThenBy(x=>x.Cost??double.MaxValue);
            if (order==2) return results.OrderBy(x=>x.Cost??double.MaxValue).ThenByDescending(x=>x.Gain);
            // A costly downgrade must never outrank a smaller loss because of its price.
            return results.OrderByDescending(x=>x.Gain>0 && x.Cost>0)
                .ThenByDescending(x=>x.Gain>0 && x.Cost>0 ? x.Gain/x.Cost.Value : 0)
                .ThenByDescending(x=>x.Gain).ThenBy(x=>x.Cost??double.MaxValue);
        }
    }

    static partial class MarketQuote
    {
        static readonly Dictionary<string,MarketBatch> batches = new Dictionary<string,MarketBatch>();
        static DateTime nextBatch;

        // Anonymous trade has a smaller complexity budget. Only trim generated ranking
        // terms, never the user's required/excluded mods, slot or price limits.
        internal static string BatchBody(string query,out bool reduced)
        {
            var q=Json.Read<Dictionary<string,object>>(query);
            var groups=q.TryGetValue("stats",out var list)
                ? ((System.Collections.IEnumerable)list).Cast<Dictionary<string,object>>()
                    .Where(g=>((System.Collections.IList)g["filters"]).Count>0).ToList()
                : new List<Dictionary<string,object>>();
            // A weighted group alone can exceed the anonymous allowance. PoB
            // supplies typical rolls for its strongest explicit modifiers instead.
            reduced=groups.RemoveAll(g=>g["type"].ToString().StartsWith("weight"))>0;
            if(reduced && q.TryGetValue("suggested",out var proposed))
            {
                var used=new HashSet<string>(groups.SelectMany(g=>((System.Collections.IEnumerable)g["filters"])
                    .Cast<Dictionary<string,object>>()).Select(f=>f["id"].ToString()));
                int room=Math.Max(0,6-used.Count);
                var mods=((System.Collections.IEnumerable)proposed).Cast<Dictionary<string,object>>()
                    .Where(m=>used.Add(m["id"].ToString())).Take(room).ToList();
                if(mods.Count>0 && groups.Count==0)
                    groups.Add(new Dictionary<string,object> {
                        ["type"]="count", ["value"]=new { min=mods.Count>=4?2:1 }, ["filters"]=mods
                    });
            }
            q.Remove("suggested");
            q["stats"]=groups;
            return Json.Write(new {query=q,sort=new {price="asc"}});
        }

        public static async Task<(MarketBatch batch,string message)> Candidates(string league,string query,Func<bool> valid)
        {
            var body=BatchBody(query,out bool reduced);
            var key=league+"|"+body;
            await Gate.WaitAsync();
            try
            {
                if (!valid()) return default;
                var now=DateTime.UtcNow;
                foreach(var old in batches.Where(x=>x.Value.Until<=now).Select(x=>x.Key).ToArray()) batches.Remove(old);
                if (batches.TryGetValue(key,out var cached)) return (cached,L("Caché","Cached"));
                if (Cooling) return (null,WaitReason(now));
                var safe=reserve>nextBatch?reserve:nextBatch;
                if (safe>now) return (null,L("Pausa preventiva · ","Safety pause · ")+Math.Ceiling((safe-now).TotalSeconds)+" s");
                if (!await Ready(true,valid)) return (null,WaitReason(DateTime.UtcNow));
                nextBatch=DateTime.UtcNow.AddSeconds(15);
                var search=await Task.Run(()=>Request("search/"+Uri.EscapeDataString(league),body));
                if (!valid()) return default;
                var ids=search["result"].Select(x=>x.Text).Distinct().Take(10).ToArray();
                var batch=new MarketBatch { Reduced=reduced, SearchId=search["id"].Text, Requested=ids.Length, Items=Array.Empty<MarketItem>() };
                if (!Regex.IsMatch(batch.SearchId,@"^[a-zA-Z0-9_-]+$") || ids.Any(x=>!Regex.IsMatch(x,@"^[a-zA-Z0-9_-]+$")) ||
                    (ids.Length==0 && search["total"].Number!=0)) throw new FormatException();
                if (ids.Length>0)
                {
                    if (!await Ready(false,valid)) return (null,WaitReason(DateTime.UtcNow));
                    var data=await Task.Run(()=>Request("fetch/"+string.Join(",",ids)+"?query="+batch.SearchId));
                    if (!data["result"].Exists) throw new FormatException();
                    batch.Items=data["result"].Take(10).Select(MarketItem.Parse).Where(x=>x!=null).ToArray();
                }
                batch.Until=DateTime.UtcNow.AddMinutes(5);
                batches[key]=batch;
                return (batch,null);
            }
            catch(Exception err)
            {
                return (null,WaitReason(DateTime.UtcNow)??L("No se pudo consultar el mercado. Revisá los filtros.","Market lookup failed. Check filters.")+" · "+err.Message);
            }
            finally { Gate.Release(); }
        }
    }
}
