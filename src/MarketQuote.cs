using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PobOverlay
{
    // User-triggered, anonymous listing samples. Never send clipboard text or account information.
    sealed class ListingPrice
    {
        public string Coin,Seller,Indexed;
        public double Amount,Ex;
        public string Name=>Coin switch {
            "divine"=>"Divine Orb","exalted"=>"Exalted Orb","chaos"=>"Chaos Orb","vaal"=>"Vaal Orb",
            "regal"=>"Regal Orb","alch"=>"Orb of Alchemy","annul"=>"Orb of Annulment","mirror"=>"Mirror of Kalandra",
            "aug"=>"Orb of Augmentation","transmute"=>"Orb of Transmutation","chance"=>"Orb of Chance",
            "artificer"=>"Artificer's Orb","wisdom"=>"Scroll of Wisdom",_=>Coin};
        public string Unit=>Coin switch {"divine"=>"div","exalted"=>"ex","chaos"=>"chaos",_=>Coin};
        public string Label=>Amount.ToString("0.####",CultureInfo.InvariantCulture)+" "+Unit;
    }
    sealed class SaleSignal
    {
        public ListingPrice Minimum,Recommended,Maximum;
        public int Support;
        public bool Cached;
        public void SetListings(List<ListingPrice> prices,DateTimeOffset now)
        {
            var ordered=prices.OrderBy(x=>x.Ex).ToList();
            Minimum=ordered.First();Maximum=ordered.Last();
            if(Partial || Stale || Crowded || Sellers<4)return;
            var fresh=ordered.GroupBy(x=>x.Seller,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())
                .Where(x=>DateTimeOffset.TryParse(x.Indexed,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var t)
                    && t<=now && now-t<TimeSpan.FromHours(48)).ToList();
            // Use an actual ask near the low end of a majority cluster, not an interpolated currency amount.
            var cluster=fresh.Select(x=>fresh.Where(y=>y.Ex>=x.Ex && y.Ex<=x.Ex*1.35).ToList())
                .OrderByDescending(g=>g.Count).FirstOrDefault();
            if(cluster==null || cluster.Count<3 || cluster.Count*2<=Sellers)return;
            var pick=cluster[(cluster.Count-1)/4];
            if(pick.Ex<=1 || ordered.Count(x=>x.Ex<pick.Ex*.7)>=2)return;
            Recommended=pick;Support=cluster.Count;
        }
        public int Sellers,Near,Old,Timed;
        public double Floor,High,Typical;
        public bool Partial;
        public bool Spread=>High>Floor*3;
        public bool Stale=>Old>=3 && Old*2>=Near;
        public bool Reliable=>Sellers>=4 && !Partial && !Spread && !Stale;
        public bool Crowded=>Near>=5 && Floor<=1 && Typical<=1.25 && !Partial && !Spread;
        public bool TryList=>Reliable && !Crowded && Typical>1 && Timed>=3 && Old==0;
        public static SaleSignal Read(IEnumerable<(string seller,double price,string indexed)> rows,bool partial,DateTimeOffset now)
        {
            var sorted=rows.Where(x=>x.seller!="" && x.price>0).GroupBy(x=>x.seller,StringComparer.OrdinalIgnoreCase)
                .Select(g=>g.OrderBy(x=>x.price).First()).OrderBy(x=>x.price).ToList();
            if(sorted.Count==0)return null;
            var signal=new SaleSignal{Sellers=sorted.Count,Floor=sorted[0].price,High=sorted.Last().price,
                Typical=sorted[(sorted.Count-1)/4].price,Partial=partial};
            foreach(var row in sorted.Where(x=>x.price<=signal.Typical*1.25))
            {
                signal.Near++;
                if(!DateTimeOffset.TryParse(row.indexed,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var time) || time>now)continue;
                signal.Timed++;
                if(now-time>=TimeSpan.FromHours(48))signal.Old++;
            }
            return signal;
        }
    }
    static partial class MarketQuote
    {
        const string Host = "https://www.pathofexile.com/api/trade2/";
        static readonly SemaphoreSlim Gate = new SemaphoreSlim(1);
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string,(DateTime until,Node rows,bool broad)> Cache = new System.Collections.Concurrent.ConcurrentDictionary<string,(DateTime,Node,bool)>();
        static DateTime pause,reserve,prevent,nextSearch,nextFetch,nextExtra;
        static string pauseFile;
        internal static void RestorePause(string file)
        {
            pauseFile=file;
            try
            {
                if(!File.Exists(file))return;
                var times=File.ReadAllLines(file);
                if(times.Length!=2)return;
                if(long.TryParse(times[0],out var server) && server>pause.Ticks && server<=DateTime.MaxValue.Ticks)pause=new DateTime(server,DateTimeKind.Utc);
                if(long.TryParse(times[1],out var local) && local>prevent.Ticks && local<=DateTime.MaxValue.Ticks)prevent=new DateTime(local,DateTimeKind.Utc);
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        static void StorePause()
        {
            if(pauseFile==null)return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(pauseFile));
                File.WriteAllLines(pauseFile,new[]{pause.Ticks.ToString(),prevent.Ticks.ToString()});
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static string WaitReason(DateTime now)
        {
            if(pause>now)return L("Límite del servidor","Server rate limit")+" · "+Math.Ceiling((pause-now).TotalSeconds)+" s";
            if(prevent>now)return L("Pausa preventiva local","Local safety pause")+" · "+Math.Ceiling((prevent-now).TotalSeconds)+" s";
            return null;
        }
        static async Task<bool> Ready(bool search,Func<bool> valid)
        {
            if(Cooling || !valid())return false;
            var wait=(search?nextSearch:nextFetch)-DateTime.UtcNow;
            if(wait>TimeSpan.Zero)await Task.Delay(wait);
            if(Cooling || !valid())return false;
            if(search)nextSearch=DateTime.UtcNow.AddSeconds(2);
            else nextFetch=DateTime.UtcNow.AddSeconds(1);
            return true;
        }
        static string L(string es,string en) => Lang.English ? en : es;

        internal static void Limits(WebHeaderCollection headers,int status,DateTime now)
        {
            var previous=pause;var previousLocal=prevent;
            void Wait(int seconds)
            {
                var until = now.AddSeconds(Math.Max(1,Math.Min(86400,seconds))+1);
                if (until>pause) pause=until;
            }
            if (int.TryParse(headers["Retry-After"],out int retry)) Wait(retry);
            else if(DateTimeOffset.TryParse(headers["Retry-After"],CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var retryAt) && retryAt.UtcDateTime>now)Wait((int)Math.Ceiling((retryAt.UtcDateTime-now).TotalSeconds));
            foreach (var rule in (headers["X-Rate-Limit-Rules"] ?? "ip").Split(','))
            {
                var key="X-Rate-Limit-"+rule.Trim();
                var windows=(headers[key] ?? "").Split(',');
                var states=(headers[key+"-State"] ?? "").Split(',');
                for (int i=0;i<Math.Min(windows.Length,states.Length);i++)
                {
                    var w=windows[i].Split(':'); var s=states[i].Split(':');
                    if (w.Length!=3 || s.Length!=3) continue;
                    if (int.TryParse(s[2],out int blocked) && blocked>0) Wait(blocked);
                    if (int.TryParse(w[0],out int max) && int.TryParse(s[0],out int used)
                        && int.TryParse(w[1],out int duration))
                    {
                        if(max<=0 || duration<=0 || used<0)continue;
                        if(blocked<=0 && status!=429 && used>=Math.Max(1,max-1))
                        {
                            var safe=now.AddSeconds(Math.Min(86400,duration)+1);
                            if(safe>prevent)prevent=safe;
                        }
                        if(used>=Math.Max(1,max-3))
                        {
                            var until=now.AddSeconds(Math.Max(1,Math.Min(86400,duration)));
                            if(until>reserve)reserve=until;
                        }
                    }
                }
            }
            if(status==429 && pause<=now)Wait(600);
            if(previous!=pause || previousLocal!=prevent)StorePause();
        }

        static Node Request(string path,string payload=null)
        {
            var r=(HttpWebRequest)WebRequest.Create(Host+path);
            r.UserAgent="PobOverlay/0.15.0 (contact: github.com/luccaOpro/poe2-overlay)";
            r.Accept="application/json"; r.AllowAutoRedirect=false;
            r.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            r.Timeout=r.ReadWriteTimeout=6000;
            if (payload!=null)
            {
                var bytes=Encoding.UTF8.GetBytes(payload);
                r.ServicePoint.Expect100Continue=false;
                r.Method="POST"; r.ContentType="application/json"; r.ContentLength=bytes.Length;
                using(var stream=r.GetRequestStream()) stream.Write(bytes,0,bytes.Length);
            }
            try
            {
                using(var response=(HttpWebResponse)r.GetResponse())
                {
                    Limits(response.Headers,(int)response.StatusCode,DateTime.UtcNow);
                    if (response.StatusCode!=HttpStatusCode.OK || !response.ContentType.Contains("json")) throw new InvalidDataException();
                    using(var stream=response.GetResponseStream())
                    using(var buffer=new MemoryStream())
                    {
                        byte[] block=new byte[8192]; int n;
                        while((n=stream.Read(block,0,block.Length))>0)
                        {
                            if(buffer.Length+n>4*1024*1024) throw new InvalidDataException();
                            buffer.Write(block,0,n);
                        }
                        return Json.Read(Encoding.UTF8.GetString(buffer.ToArray()));
                    }
                }
            }
            catch(WebException err) when(err.Response is HttpWebResponse)
            {
                using(var response=(HttpWebResponse)err.Response) Limits(response.Headers,(int)response.StatusCode,DateTime.UtcNow);
                throw;
            }
        }

        internal static string Query(string basis, string rarity, Node details, bool broad, out string label)
        {
            var groups = new List<object>();
            label = L("Mercado","Market");
            var filters = new Dictionary<string,object> {
                ["type_filters"]=new { filters=new {rarity=new {option=rarity.ToLowerInvariant()}} }
            };
            if(rarity=="Normal" && details!=null && details["craftLevel"].Int>0)
                filters["misc_filters"]=new {filters=new {ilvl=new {min=details["craftLevel"].Int},corrupted=new {option="false"}}};
            if (rarity != "Normal")
            {
                if (details == null) return null;
                var explicitMods = new Dictionary<string,object>();
                var implicitMods = new Dictionary<string,object>();
                bool partial = details["unsupported"].Count > 0;
                foreach (var mod in details["mods"])
                {
                    string kind=mod["kind"].Text;
                    if (kind!="explicit" && kind!="implicit") continue;
                    var ids=mod["ids"].Select(n=>n.Text).Where(id=>id.StartsWith(kind+".stat_",StringComparison.Ordinal)).Distinct().ToArray();
                    if (ids.Length!=1) { partial=true; continue; }
                    string id=ids[0];
                    var values=new Dictionary<string,double>();
                    if (mod["value"].Number is double amount)
                    {
                        double v=mod["invert"].True ? -amount : amount;
                        double delta=mod["isOption"].True ? 0 : Math.Abs(v)*(broad ? .25 : .15);
                        int digits=Math.Abs(v%1)>0.0001 ? 2 : 0;
                        double scale=Math.Pow(10,digits);
                        values["min"]=Math.Ceiling((v-delta)*scale-1e-8)/scale;
                        values["max"]=Math.Floor((v+delta)*scale+1e-8)/scale;
                        if(mod["craftMinimum"].True){values["min"]=v;values.Remove("max");}
                    }
                    var target=kind=="explicit" ? explicitMods : implicitMods;
                    if (target.ContainsKey(id)) partial=true;
                    target[id]=new { id, value=values };
                }
                var primary=details["defences"].Where(d=>new[]{"ar","ev","es","dps"}.Contains(d["id"].Text) && d["value"].Number>0)
                    .OrderByDescending(d=>d["value"].Number).FirstOrDefault();
                if(primary!=null)
                {
                    var min=Math.Floor(primary["value"].Number.Value*(broad?.75:.85));
                    if(min>0) filters["equipment_filters"]=new {filters=new Dictionary<string,object>{{primary["id"].Text,new {min}}}};
                }
                int count=explicitMods.Count;
                if (partial && details["craftTarget"].True) return null;
                bool batch=details["craftBatch"].True;
                if(!batch && (count==0 || (rarity=="Rare" && count<2))) return null;
                if(batch && details["outcomes"].Count>0)
                {
                    var any=new List<object>();
                    foreach(var outcome in details["outcomes"])
                    {
                        string id="explicit.stat_"+outcome["hash"].Text;
                        if(!Regex.IsMatch(id,@"^explicit\.stat_\d+$") || explicitMods.ContainsKey(id) ||
                            !outcome["min"].Number.HasValue || !outcome["max"].Number.HasValue)return null;
                        any.Add(new {id,value=new {min=outcome["min"].Number,max=outcome["max"].Number}});
                    }
                    groups.Add(new {type="count",value=new {min=1},filters=any.ToArray()});
                }
                int required=broad && !details["craftTarget"].True && rarity=="Rare" && count>=4 ? count-1 : count;
                if (count==0 && batch) { }
                else if (required==count) groups.Add(new {type="and",filters=explicitMods.Values.ToArray()});
                else groups.Add(new {type="count",value=new {min=required},filters=explicitMods.Values.ToArray()});
                if (implicitMods.Count>0) groups.Add(new {type="and",filters=implicitMods.Values.ToArray()});
                if(details["craftLevel"].Int>0) filters["misc_filters"]=new {filters=new {ilvl=new {min=details["craftLevel"].Int},corrupted=new {option="false"}}};
                else filters["misc_filters"]=new {filters=new {corrupted=new {option=details["item"]["corrupted"].True ? "true" : "false"}}};
                label=(required<count ? L("Mín.","Min.") : broad ? L("Aprox.","Similar") : L("Afijos","Mods"))+" "+required+"/"+count+(partial ? L(" parcial"," partial") : "");
                if(primary!=null) label+=" · "+primary["id"].Text.ToUpperInvariant()+" ≥ "+Math.Floor(primary["value"].Number.Value*(broad?.75:.85));
            }
            if(groups.Count==0) groups.Add(new {type="and",filters=new object[0]});
            return Json.Write(new { query=new { status=new {option="securable"},type=basis,stats=groups,filters }, sort=new {price="asc"} });
        }

        internal static string Coverage(Node result,string body,string basis,string rarity)=>Coverage(result,body,basis,rarity,out _);
        static string Coverage(Node result,string body,string basis,string rarity,out bool incomplete)
        {
            incomplete=false;
            if(result==null || body==null || rarity=="Normal") return "";
            var group=Json.Read(body)["query"]["stats"].FirstOrDefault();
            if(group==null || group["filters"].Count==0) return "";
            int full=0,total=0,minimum=0;
            int requested=group["filters"].Count;
            int needed=group["type"].Text=="count" ? group["value"]["min"].Int : requested;
            foreach(var row in result["result"])
            {
                var item=row["item"];
                if(item["baseType"].Text!=basis || item["rarity"].Text!=rarity || !(row["listing"]["price"]["amount"].Number>0)) continue;
                total++;
                bool Match(Node filter)
                {
                    var id=filter["id"].Text;
                    return item["explicitMods"].Any(mod=>{
                        string hash=mod["hash"].Text;
                        if(hash!=id && hash!="stat."+id) return false;
                        var min=filter["value"]["min"].Number;
                        var max=filter["value"]["max"].Number;
                        if(!min.HasValue && !max.HasValue) return true;
                        var numbers=Regex.Matches(mod["description"].Text,@"[-+]?\d+(?:\.\d+)?");
                        return numbers.Count==1 && double.TryParse(numbers[0].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)
                            && (!min.HasValue || value>=min) && (!max.HasValue || value<=max);
                    });
                }
                int matched=group["filters"].Count(Match);
                if(matched>=needed) minimum++;
                if(matched==requested) full++;
            }
            incomplete=group["type"].Text!="count" && full!=total;
            if(total==0) return "";
            string complete=L("Todos los afijos explícitos buscados","All requested explicit mods")+" "+full+"/"+total;
            return "\n"+L("Anuncios verificados · ","Verified listings · ")+(needed<requested ? L("Mínimo ","Minimum ")+minimum+"/"+total+" · " : "")+complete;
        }

        internal static string Sample(Node result,string basis,string rarity,string label,Func<string,double?> rate=null,string body=null,Action<double> observed=null,Action<double> indicative=null,Action<SaleSignal> signal=null)
        {
            if (result == null) return L("Sin ofertas de compra inmediata","No instant buyout listings");
            var offers=result["result"].Where(x=>x["item"]["baseType"].Text==basis && x["item"]["rarity"].Text==rarity)
                .Select(x=>x["listing"]).Where(p=>p["price"]["amount"].Number>0 && Regex.IsMatch(p["price"]["currency"].Text,@"^[a-z0-9_-]+$")).ToList();
            if(offers.Count==0) return L("Sin precios comparables","No comparable prices");
            var coverage=Coverage(result,body,basis,rarity,out bool incomplete);
            bool mixed=offers.Select(p=>p["price"]["currency"].Text).Distinct().Count()>1;
            var original=new List<ListingPrice>();
            var values=new List<(string seller,double price,string currency,string indexed)>();
            foreach(var offer in offers)
            {
                var coin=offer["price"]["currency"].Text;
                double price=offer["price"]["amount"].Number.Value;
                var factor=coin=="exalted" ? 1.0 : rate?.Invoke(coin);
                original.Add(new ListingPrice{Amount=price,Coin=coin,Ex=price*(factor??0),Seller=offer["account"]["name"].Text,Indexed=offer["indexed"].Text});
                if(mixed && factor>0) {price*=factor.Value;coin="exalted";}
                values.Add((offer["account"]["name"].Text,price,coin,offer["indexed"].Text));
            }
            string F(double v)=>v.ToString(v>=10?"0.#":v>=0.01?"0.##":"0.####",CultureInfo.InvariantCulture);
            string Format(IGrouping<string,(string seller,double price,string currency,string indexed)> group)
            {
                var sorted=group.GroupBy(x=>x.seller,StringComparer.OrdinalIgnoreCase).Select(g=>g.Min(v=>v.price)).OrderBy(x=>x).ToArray();
                int n=sorted.Length;
                string unit=group.Key switch {"exalted"=>"ex","divine"=>"div",_=>group.Key};
                double median=(sorted[(n-1)/2]+sorted[n/2])/2;
                string amount=n>=3 ? "≈ "+F(median)+" "+unit+"  ·  "+L("Desde ","From ")+F(sorted[0])+" "+unit :
                    F(sorted[0])+(sorted.Last()>sorted[0]?"–"+F(sorted.Last()):"")+" "+unit;
                bool weak=label.Contains("partial") || label.Contains("parcial") || label.StartsWith("Min.") || label.StartsWith("Mín.") || n<4 || sorted.Last()>sorted.First()*3 || group.Any(x=>x.seller=="");
                if(values.All(v=>v.currency==group.Key))
                {
                    var ex=group.Key=="exalted"?1.0:rate?.Invoke(group.Key);
                    if(ex>0)
                    {
                        var read=SaleSignal.Read(group.Select(x=>(x.seller,x.price*ex.Value,x.indexed)),
                            label.Contains("partial") || label.Contains("parcial") || label.StartsWith("Min.") || label.StartsWith("Mín.") ||
                            label.StartsWith("Similar") || label.StartsWith("Aprox.") || group.Any(x=>x.seller==""),DateTimeOffset.UtcNow);
                        if(read!=null)
                        {
                            weak|=!read.Reliable;
                            if(incomplete && signal!=null)read.Partial=true;
                            read.SetListings(original,DateTimeOffset.UtcNow);
                            signal?.Invoke(read);
                            if(read.Spread && n>=4)amount=L("Anuncios ","Listings ")+F(sorted[0])+"–"+F(sorted.Last())+" "+unit;
                        }
                    }
                }
                if((observed!=null || indicative!=null) && values.All(v=>v.currency==group.Key))
                {
                    var factor=group.Key=="exalted"?1.0:rate?.Invoke(group.Key);
                    if(factor>0)
                    {
                        if(!weak)observed?.Invoke(median*factor.Value);
                        else if(n>=4 && group.All(x=>x.seller!=""))indicative?.Invoke(median*factor.Value);
                    }
                }
                return amount+"  ·  "+n+L(n==1?" vendedor":" vendedores",n==1?" seller":" sellers")+(weak?L(" · baja confianza"," · low confidence"):L(" · confianza media"," · medium confidence"));
            }
            return label+"  ·  "+string.Join("\n",values.GroupBy(x=>x.currency).Select(Format))+coverage;
        }

        internal static bool Cooling=>DateTime.UtcNow<pause || DateTime.UtcNow<prevent;
        public static async Task<string> Check(string league,string basis,string rarity,Func<bool> valid,Node details=null,Func<string,double?> rate=null,Action<double> observed=null,Action<double> indicative=null,Action<SaleSignal> signal=null,Action<string> progress=null)
        {
            var body=Query(basis,rarity,details,false,out var label);
            if (body==null) return L("Sin afijos suficientes para comparar","Insufficient comparable modifiers");
            string key=league+"|"+body;
            if(!valid())return null;
            if(Cache.TryGetValue(key,out var fast) && fast.until>DateTime.UtcNow)
            {
                if(fast.broad)body=Query(basis,rarity,details,true,out label);
                return Sample(fast.rows,basis,rarity,label,rate,body,observed,indicative,m=>{m.Cached=true;signal?.Invoke(m);});
            }
            if(signal!=null && details?["craftBatch"].True!=true && !Cooling)await Task.Delay(100);
            if(!valid())return null;
            await Gate.WaitAsync();
            try
            {
                if(!valid()) return null;
                if(Cache.TryGetValue(key,out var hit) && hit.until>DateTime.UtcNow)
                {
                    if(hit.broad) body=Query(basis,rarity,details,true,out label);
                    return Sample(hit.rows,basis,rarity,label,rate,body,observed,indicative,signal);
                }
                bool background=details!=null && details["backgroundCraft"].True;
                if(Cooling)return WaitReason(DateTime.UtcNow);
                if(background && (reserve>DateTime.UtcNow || nextExtra>DateTime.UtcNow))return null;
                if(!await Ready(true,valid))return WaitReason(DateTime.UtcNow);
                if(background)nextExtra=DateTime.UtcNow.AddSeconds(30);
                bool expanded=false;
                string path="search/"+Uri.EscapeDataString(league);
                progress?.Invoke(L("Buscando comparables…","Finding comparable items…"));
                var search=await Task.Run(()=>Request(path,body));
                if(!valid()) return null;
                if (rarity!="Normal" && !details["craftBatch"].True && search["result"].Count<(signal==null?3:1) && !Cooling && reserve<=DateTime.UtcNow)
                {
                    string relaxed=Query(basis,rarity,details,true,out var widerLabel);
                    if(relaxed!=body)
                    {
                        if(!await Ready(true,valid))return WaitReason(DateTime.UtcNow);
                        progress?.Invoke(L("Sin coincidencias exactas · ampliando…","No exact matches · expanding…"));
                        var wider=await Task.Run(()=>Request(path,relaxed));
                        if(!valid()) return null;
                        if(wider["result"].Count>search["result"].Count) {body=relaxed;search=wider;label=widerLabel;expanded=true;}
                    }
                }
                Node rows=null;
                if(search["total"].Number!=0)
                {
                    if(background && reserve>DateTime.UtcNow)return null;
                    if(!await Ready(false,valid))return WaitReason(DateTime.UtcNow);
                    var ids=search["result"].Take(10).Select(n=>n.Text).ToArray();
                    if(ids.Length==0 || ids.Any(x=>!Regex.IsMatch(x,"^[a-zA-Z0-9_-]+$")) || search["id"].Text=="") throw new InvalidDataException();
                    progress?.Invoke(L("Leyendo precios · ","Reading prices · ")+ids.Length+L(" anuncios…"," listings…"));
                    var result=await Task.Run(()=>Request("fetch/"+string.Join(",",ids)+"?query="+Uri.EscapeDataString(search["id"].Text)));
                    if(!result["result"].Exists) throw new InvalidDataException();
                    // Keep only the fields needed to price and group listings.
                    var idsBySeller=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
                    rows=Json.Read(Json.Write(new {result=result["result"].Select(x=>{
                        var seller=x["listing"]["account"]["name"].Text;
                        if(!idsBySeller.ContainsKey(seller)) idsBySeller[seller]=idsBySeller.Count+1;
                        var p=x["listing"]["price"];
                        return new {item=new {baseType=x["item"]["baseType"].Text,rarity=x["item"]["rarity"].Text,
                            explicitMods=x["item"]["explicitMods"].Select(m=>new {hash=m["hash"].Text,description=m["description"].Text}).ToArray()},
                            listing=new {indexed=x["listing"]["indexed"].Text,account=new {name=seller==""?"":idsBySeller[seller].ToString()},price=new {amount=p["amount"].Number,currency=p["currency"].Text}}};
                    }).ToArray()}));

                }
                foreach(var old in Cache.Where(x=>x.Value.until<DateTime.UtcNow).Select(x=>x.Key).ToArray()) Cache.TryRemove(old,out _);
                Cache[key]=(DateTime.UtcNow.AddMinutes(5),rows,expanded);
                return Sample(rows,basis,rarity,label,rate,body,observed,indicative,signal);
            }
            catch(Exception e)
            {
                if(Cooling)return WaitReason(DateTime.UtcNow);
                System.Diagnostics.Debug.WriteLine(e.Message);
                return L("No se pudo consultar el mercado","Market lookup failed");
            }
            finally {Gate.Release();}
        }
    }
}
