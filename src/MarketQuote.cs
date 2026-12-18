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
    static class MarketQuote
    {
        const string Host = "https://www.pathofexile.com/api/trade2/";
        static readonly SemaphoreSlim Gate = new SemaphoreSlim(1);
        static readonly Dictionary<string,(DateTime until,Node rows,bool broad)> Cache = new Dictionary<string,(DateTime,Node,bool)>();
        static DateTime pause;
        static string L(string es,string en) => Lang.English ? en : es;

        static void Limits(HttpWebResponse response)
        {
            var now = DateTime.UtcNow;
            void Wait(int seconds)
            {
                var until = now.AddSeconds(Math.Max(1,Math.Min(86400,seconds))+1);
                if (until>pause) pause=until;
            }
            var headers=response.Headers;
            if (int.TryParse(headers["Retry-After"],out int retry)) Wait(retry);
            else if ((int)response.StatusCode==429) Wait(300);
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
                        && int.TryParse(w[1],out int duration) && used>=max-1) Wait(duration);
                }
            }
        }

        static Node Request(string path,string payload=null)
        {
            var r=(HttpWebRequest)WebRequest.Create(Host+path);
            r.UserAgent="PobOverlay/0.14.1 (contact: github.com/luccaOpro/poe2-overlay)";
            r.Accept="application/json"; r.AllowAutoRedirect=false;
            r.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            r.Timeout=r.ReadWriteTimeout=6000;
            if (payload!=null)
            {
                var bytes=Encoding.UTF8.GetBytes(payload);
                r.Method="POST"; r.ContentType="application/json"; r.ContentLength=bytes.Length;
                using(var stream=r.GetRequestStream()) stream.Write(bytes,0,bytes.Length);
            }
            try
            {
                using(var response=(HttpWebResponse)r.GetResponse())
                {
                    Limits(response);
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
                using(var response=(HttpWebResponse)err.Response) Limits(response);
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

        internal static string Coverage(Node result,string body,string basis,string rarity)
        {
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
            if(total==0) return "";
            string complete=L("Todos los afijos explícitos buscados","All requested explicit mods")+" "+full+"/"+total;
            return "\n"+L("Anuncios verificados · ","Verified listings · ")+(needed<requested ? L("Mínimo ","Minimum ")+minimum+"/"+total+" · " : "")+complete;
        }

        internal static string Sample(Node result,string basis,string rarity,string label,Func<string,double?> rate=null,string body=null,Action<double> observed=null,Action<double> indicative=null)
        {
            if (result == null) return L("Sin ofertas de compra inmediata","No instant buyout listings");
            var offers=result["result"].Where(x=>x["item"]["baseType"].Text==basis && x["item"]["rarity"].Text==rarity)
                .Select(x=>x["listing"]).Where(p=>p["price"]["amount"].Number>0 && Regex.IsMatch(p["price"]["currency"].Text,@"^[a-z0-9_-]+$")).ToList();
            if(offers.Count==0) return L("Sin precios comparables","No comparable prices");
            bool mixed=offers.Select(p=>p["price"]["currency"].Text).Distinct().Count()>1;
            var values=new List<(string seller,double price,string currency)>();
            foreach(var offer in offers)
            {
                var coin=offer["price"]["currency"].Text;
                double price=offer["price"]["amount"].Number.Value;
                var factor=coin=="exalted" ? 1.0 : rate?.Invoke(coin);
                if(mixed && factor>0) {price*=factor.Value;coin="exalted";}
                values.Add((offer["account"]["name"].Text,price,coin));
            }
            string F(double v)=>v.ToString(v>=10?"0.#":v>=0.01?"0.##":"0.####",CultureInfo.InvariantCulture);
            string Format(IGrouping<string,(string seller,double price,string currency)> group)
            {
                var sorted=group.GroupBy(x=>x.seller,StringComparer.OrdinalIgnoreCase).Select(g=>g.Min(v=>v.price)).OrderBy(x=>x).ToArray();
                int n=sorted.Length;
                string unit=group.Key switch {"exalted"=>"ex","divine"=>"div",_=>group.Key};
                double median=(sorted[(n-1)/2]+sorted[n/2])/2;
                string amount=n>=3 ? "≈ "+F(median)+" "+unit+"  ·  "+L("Desde ","From ")+F(sorted[0])+" "+unit :
                    F(sorted[0])+(sorted.Last()>sorted[0]?"–"+F(sorted.Last()):"")+" "+unit;
                bool weak=label.Contains("partial") || label.Contains("parcial") || label.StartsWith("Min.") || label.StartsWith("Mín.") || n<4 || sorted.Last()>sorted.First()*3 || group.Any(x=>x.seller=="");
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
            return label+"  ·  "+string.Join("\n",values.GroupBy(x=>x.currency).Select(Format))+Coverage(result,body,basis,rarity);
        }

        internal static bool Cooling=>DateTime.UtcNow<pause;
        public static async Task<string> Check(string league,string basis,string rarity,Func<bool> valid,Node details=null,Func<string,double?> rate=null,Action<double> observed=null,Action<double> indicative=null)
        {
            var body=Query(basis,rarity,details,false,out var label);
            if (body==null) return L("Sin afijos suficientes para comparar","Insufficient comparable modifiers");
            string key=league+"|"+body;
            await Gate.WaitAsync();
            try
            {
                if(!valid()) return null;
                if(Cache.TryGetValue(key,out var hit) && hit.until>DateTime.UtcNow)
                {
                    if(hit.broad) body=Query(basis,rarity,details,true,out label);
                    return Sample(hit.rows,basis,rarity,label,rate,body,observed,indicative);
                }
                if(pause>DateTime.UtcNow) return L("Mercado en pausa","Market cooldown")+" · "+Math.Ceiling((pause-DateTime.UtcNow).TotalSeconds)+" s";
                bool expanded=false;
                string path="search/"+Uri.EscapeDataString(league);
                var search=await Task.Run(()=>Request(path,body));
                if(!valid()) return null;
                if (rarity!="Normal" && !details["craftBatch"].True && search["result"].Count<3 && pause<=DateTime.UtcNow)
                {
                    string relaxed=Query(basis,rarity,details,true,out var widerLabel);
                    if(relaxed!=body)
                    {
                        var wider=await Task.Run(()=>Request(path,relaxed));
                        if(!valid()) return null;
                        if(wider["result"].Count>search["result"].Count) {body=relaxed;search=wider;label=widerLabel;expanded=true;}
                    }
                }
                Node rows=null;
                if(search["total"].Number!=0)
                {
                    var ids=search["result"].Take(10).Select(n=>n.Text).ToArray();
                    if(ids.Length==0 || ids.Any(x=>!Regex.IsMatch(x,"^[a-zA-Z0-9_-]+$")) || search["id"].Text=="") throw new InvalidDataException();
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
                            listing=new {account=new {name=seller==""?"":idsBySeller[seller].ToString()},price=new {amount=p["amount"].Number,currency=p["currency"].Text}}};
                    }).ToArray()}));

                }
                foreach(var old in Cache.Where(x=>x.Value.until<DateTime.UtcNow).Select(x=>x.Key).ToArray()) Cache.Remove(old);
                Cache[key]=(DateTime.UtcNow.AddMinutes(5),rows,expanded);
                return Sample(rows,basis,rarity,label,rate,body,observed,indicative);
            }
            catch(Exception e)
            {
                if(pause>DateTime.UtcNow) return L("Límite del mercado","Market cooldown")+" · "+Math.Ceiling((pause-DateTime.UtcNow).TotalSeconds)+" s";
                System.Diagnostics.Debug.WriteLine(e.Message);
                return L("No se pudo consultar el mercado","Market lookup failed");
            }
            finally {Gate.Release();}
        }
    }
}
