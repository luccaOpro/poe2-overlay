using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace PobOverlay
{
    // Public calculator data, fetched as text only. Never execute the JS assignment.
    sealed class CraftWeights
    {
        const string Url="https://www.craftofexile.com/json/poe2/main/poec_data.json";
        readonly Dictionary<string,string> bases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,Node> mods;
        readonly Node data;
        internal CraftWeights(string raw)
        {
            if(!raw.StartsWith("poecd=",StringComparison.Ordinal))throw new InvalidDataException();
            data=Json.Read(raw.Substring(6).TrimEnd('\r','\n',' ',';'));
            mods=data["modifiers"]["seq"].ToDictionary(x=>x["id_modifier"].Text);
            foreach(var items in data["bitems"]["seq"].Where(x=>x["is_legacy"].Text=="0").GroupBy(x=>x["name_bitem"].Text,StringComparer.OrdinalIgnoreCase))
                if(items.Select(x=>x["id_base"].Text).Distinct().Count()==1 && items.All(x=>!x["exmods"].Exists && !x["tgb"].Exists))
                    bases[items.Key]=items.First()["id_base"].Text;
            if(bases.Count==0 || mods.Count==0 || !data["tiers"].Exists)throw new InvalidDataException();
        }
        internal static CraftWeights Load(string folder)
        {
            var path=Path.Combine(folder,"coe-weights-v1.txt");
            if(File.Exists(path) && File.GetLastWriteTimeUtc(path)>DateTime.UtcNow.AddDays(-1))
                try{return new CraftWeights(File.ReadAllText(path));}catch(Exception){}
            var req=(HttpWebRequest)WebRequest.Create(Url);
            req.UserAgent="PobOverlay (github.com/luccaOpro/poe2-overlay)";
            req.Timeout=req.ReadWriteTimeout=12000;
            req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            using(var res=req.GetResponse())
            using(var stream=res.GetResponseStream())
            using(var buf=new MemoryStream())
            {
                var bytes=new byte[32768];int n;
                while((n=stream.Read(bytes,0,bytes.Length))>0)
                {
                    if(buf.Length+n>12000000)throw new InvalidDataException();
                    buf.Write(bytes,0,n);
                }
                var raw=Encoding.UTF8.GetString(buf.ToArray());
                var table=new CraftWeights(raw);
                try{Directory.CreateDirectory(folder);File.WriteAllText(path,raw);}catch(IOException){}catch(UnauthorizedAccessException){}
                return table;
            }
        }
        internal Dictionary<string,double> Chances(CraftItem it,string orb,bool exact=false)
        {
            if(!it.CanPlan || !bases.TryGetValue(it.Base,out string id) || (orb!=it.Next && !(orb=="Regal Orb" && it.Rarity=="Magic")))return null;
            var legal=it.Legal(orb).ToLookup(m=>m.Group);
            var seen=new HashSet<string>();
            var matched=new HashSet<string>();
            var chances=new Dictionary<string,double>();
            double total=0;
            foreach(var key in data["basemods"][id])
            {
                if(!mods.TryGetValue(key.Text,out var mod))return null;
                string side=mod["affix"].Text;
                if(mod["id_mgroup"].Text!="1" || (side!="prefix" && side!="suffix"))continue;
                if(mod["tgb"].Exists || mod["ntgb"].Text!="0")return null;
                var groups=Json.Read<string[]>(mod["modgroups"].Text);
                if(groups==null || groups.Length!=1)return null;
                string group=groups[0];
                seen.Add(group);
                int cap=orb=="Orb of Augmentation"?1:3;
                if(it.Used.Contains(group) || (side=="prefix"?it.Prefix:it.Suffix)>=cap)continue;
                var tiers=data["tiers"][key.Text][id];
                if(tiers.Count==0)return null;
                foreach(var tier in tiers)
                {
                    if(!int.TryParse(tier["ilvl"].Text,out int level) || !int.TryParse(tier["weighting"].Text,out int weight) || weight<0)return null;
                    if(level>it.Level || weight==0)continue;
                    total+=weight;
                    var eligible=legal[group].Where(m=>m.Level==level && m.Side.ToLowerInvariant()==side && CraftData.Shape(m.Line)==CraftData.Shape(mod["name_modifier"].Text)).ToList();
                    if(exact && eligible.Count!=1)continue;
                    foreach(var m in legal[group].Where(m=>m.Side.ToLowerInvariant()==side && m.Level<=level))
                    {
                        if(exact && m.Level!=level)continue;
                        if(CraftData.Shape(m.Line)!=CraftData.Shape(mod["name_modifier"].Text))continue;
                        if(m.Level==level && m.TargetMin.HasValue)
                        {
                            var numbers=Json.Read(tier["nvalues"].Text);
                            var first=numbers.FirstOrDefault();
                            if(first==null || (first.Number??first.FirstOrDefault()?.Number)!=m.TargetMin)continue;
                        }
                        if(m.Level==level)matched.Add(m.Id);
                        chances.TryGetValue(m.Id,out double old);
                        chances[m.Id]=old+weight;
                    }
                }
            }
            if(total<=0 || !it.Used.All(seen.Contains))return null;
            return chances.Where(p=>matched.Contains(p.Key)).ToDictionary(p=>p.Key,p=>100*p.Value/total);
        }
    }
}
