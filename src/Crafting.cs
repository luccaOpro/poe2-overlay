using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PobOverlay
{
    sealed class CraftMod
    {
        public string Id,Group,Name,Line,Hash,Side,File;
        public int Level,Tier;
        public string[] Tags;
        public int[] Weights;
        public bool Fits(HashSet<string> tags)
        {
            for(int i=0;i<Tags.Length && i<Weights.Length;i++) if(tags.Contains(Tags[i])) return Weights[i]>0;
            return false;
        }
        public CraftMod AtTier(int tier)
        {
            var copy=(CraftMod)MemberwiseClone();
            copy.Tier=tier;
            return copy;
        }
        public double? TargetMin
        {
            get
            {
                var match=Regex.Match(Line,@"^\+?\(?(\d+(?:\.\d+)?)");
                if(!match.Success || Line.Contains(") to (") || Line.Contains("reduced ")) return null;
                return double.TryParse(match.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double x)?x:(double?)null;
            }
        }
        public double? MaxRoll
        {
            get
            {
                var range=Regex.Match(Line,@"^\+?\([\d.]+-([\d.]+)\)");
                return range.Success && double.TryParse(range.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double max)?max:TargetMin;
            }
        }
        public string Label=>"T"+Tier+"  ·  "+Line;
    }
    sealed class CraftData
    {
        public readonly List<CraftMod> Mods=new List<CraftMod>();
        public readonly Dictionary<string,(string type,HashSet<string> tags)> Bases=new Dictionary<string,(string,HashSet<string>)>(StringComparer.OrdinalIgnoreCase);
        public readonly List<(string name,string type,string id)> Essences=new List<(string,string,string)>();
        static string Grab(string s,string re)=>Regex.Match(s,re).Groups[1].Value;
        public CraftData(string pob)
        {
            string root=Path.Combine(pob,"Data");
            foreach(var f in Directory.GetFiles(Path.Combine(root,"Bases"),"*.lua"))
            foreach(var block in File.ReadAllText(f).Split(new[]{"itemBases["},StringSplitOptions.RemoveEmptyEntries))
            {
                var name=Grab(block,"\\bname = \"([^\"]+)\"");
                var type=Grab(block,"\\btype = \"([^\"]+)\"");
                var tags=Regex.Matches(Grab(block,@"tags = \{([^}]*)"),@"(\w+) = true").Cast<Match>().Select(m=>m.Groups[1].Value);
                if(name!="") Bases[name]=(type,new HashSet<string>(tags));
            }
            foreach(var file in new[]{"ModItem","ModJewel","ModFlask","ModCharm"})
            {
                var path=Path.Combine(root,file+".lua");
                if(!File.Exists(path)) continue;
                foreach(var l in File.ReadLines(path))
                {
                    var m=Regex.Match(l,"^\\s*\\[\"([^\"]+)\"\\] = \\{ type = \"(Prefix|Suffix)\", affix = \"([^\"]*)\", \"([^\"]+)\"");
                    if(!m.Success || !int.TryParse(Grab(l,@"level = (\d+)"),out int level)) continue;
                    var group=Grab(l,"group = \"([^\"]+)\"");
                    if(group=="") continue;
                    Mods.Add(new CraftMod{File=file,Id=m.Groups[1].Value,Side=m.Groups[2].Value,Name=m.Groups[3].Value,Line=m.Groups[4].Value,Level=level,Group=group,
                        Hash=Regex.Matches(l,@"\[\d+\] =").Count==1 && l.Substring(m.Length).TrimStart(',',' ').StartsWith("statOrder") ? Grab(l,@"tradeHashes = \{ \[(\d+)\]"):"",
                        Tags=Regex.Matches(Grab(l,@"weightKey = \{([^}]*)"),@"\w+").Cast<Match>().Select(x=>x.Value).ToArray(),
                        Weights=Regex.Matches(Grab(l,@"weightVal = \{([^}]*)"),@"-?\d+").Cast<Match>().Select(x=>int.Parse(x.Value)).ToArray()});
                }
            }
            foreach(var l in File.ReadLines(Path.Combine(root,"Essence.lua")))
            {
                var name=Grab(l,"name = \"([^\"]+)\"");
                if(!Regex.IsMatch(name,@"^(Lesser |Greater )?Essence of ")) continue;
                foreach(Match pair in Regex.Matches(Grab(l,@"mods = \{([^}]*)"),"\\[\"([^\"]+)\"\\] = \"([^\"]+)\""))
                    Essences.Add((name,pair.Groups[1].Value,pair.Groups[2].Value));
            }
            if(Bases.Count==0 || Mods.Count==0) throw new InvalidDataException();
        }
        public CraftItem Inspect(string text,string basis,string rarity)
        {
            var item=new CraftItem{Base=basis,Rarity=rarity};
            int.TryParse(Grab(text,@"(?m)^Item Level:\s*(\d+)"),out item.Level);
            if(string.IsNullOrEmpty(basis) || !Bases.TryGetValue(basis,out var b)) return item;
            item.Type=b.type;
            var file=b.type.Contains("Jewel")?"ModJewel":b.type.Contains("Flask")?"ModFlask":b.type.Contains("Charm")?"ModCharm":"ModItem";
            item.Standard=file=="ModItem" && b.tags.Overlaps(new[]{"armour","weapon","onehand","twohand","sceptre","bow","crossbow","staff","wand","talisman","ring","amulet","belt","quiver","shield","focus"});
            item.Known=item.Level>0 && (rarity=="Magic" || rarity=="Rare" || rarity=="Normal");
            item.Locked=Regex.IsMatch(text,@"(?im)^(Corrupted|Mirrored|Sanctified|Unidentified|Unmodifiable|Desecrated|Fractured Item|Split)\s*$|\((fractured|desecrated|mutated)\)|\{ (?:Fractured|Desecrated|Mutated)");
            foreach(var group in Mods.Where(m=>m.File==file && m.Fits(b.tags)).GroupBy(m=>m.Group))
            {
                var levels=group.Select(x=>x.Level).Distinct().OrderByDescending(x=>x).ToList();
                foreach(var m in group.Where(x=>x.Level<=item.Level))
                {
                    item.Pool.Add(m.AtTier(levels.IndexOf(m.Level)+1));
                }
            }
            var lines=text.Replace("\r","").Split('\n');
            for(int i=0;i<lines.Length;i++)
            {
                var h=Regex.Match(lines[i],"^\\{\\s*(Prefix|Suffix) Modifier\\s*(?:\"([^\"]+)\")?");
                if(!h.Success) continue;
                bool pre=h.Groups[1].Value=="Prefix";
                if(pre) item.Prefix++;else item.Suffix++;
                string roll=i+1<lines.Length?lines[i+1].Trim():"";
                var found=item.Pool.Where(m=>m.Side==h.Groups[1].Value && m.Name.Equals(h.Groups[2].Value,StringComparison.OrdinalIgnoreCase)).ToArray();
                if(found.Length!=1) found=found.Where(m=>Shape(m.Line)==Shape(roll)).ToArray();
                if(string.IsNullOrWhiteSpace(roll) || roll.StartsWith("{") || roll.StartsWith("---")) item.Known=false;
                var mod=found.Length==1?found[0]:null;
                if(mod==null || !item.Used.Add(mod.Group)) item.Known=false;
                item.Rolls.Add((pre,roll,mod));
            }
            if(item.Prefix+item.Suffix==0 && (rarity=="Magic" || rarity=="Rare") && !text.Contains("{"))
                InferSimple(item,lines);
            int count=item.Prefix+item.Suffix;
            if(item.Pool.Count==0 || (rarity=="Normal"?count!=0:count==0) || item.Prefix>item.Limit || item.Suffix>item.Limit ||
                !item.Inferred && Regex.Matches(text,@"(?im)^\{\s*(?:Prefix|Suffix) Modifier").Count!=count) item.Known=false;
            if(item.CanPlan && rarity=="Magic")
                foreach(var e in Essences.Where(x=>x.type==b.type))
                {
                    var mod=item.Pool.FirstOrDefault(x=>x.Id==e.id);
                    if(mod!=null && !item.Used.Contains(mod.Group)) item.Options.Add((e.name,mod));
                }
            return item;
        }
        // Ctrl+C omits affix headers. Only accept an unambiguous stat, range and side.
        static void InferSimple(CraftItem item,string[] lines)
        {
            int start=Array.FindIndex(lines,x=>x.StartsWith("Item Level:"));
            if(start<0)return;
            var candidates=item.Pool.Where(m=>!string.IsNullOrEmpty(m.Hash)).ToLookup(m=>Shape(m.Line));
            foreach(var raw in lines.Skip(start+1))
            {
                string line=raw.Trim();
                if(line=="" || line.StartsWith("---") || Regex.IsMatch(line,@"\((implicit|rune|enchant|crafted by vendor)\)$",RegexOptions.IgnoreCase))continue;
                var nums=Regex.Matches(line,@"\d+(?:\.\d+)?");
                if(nums.Count!=1 || !double.TryParse(nums[0].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)){item.Known=false;return;}
                var found=candidates[Shape(line)].Where(m=>m.TargetMin<=value && m.MaxRoll>=value && m.Line.StartsWith("+")==line.StartsWith("+")).ToList();
                if(found.Count>1 && item.Rarity=="Magic")
                {
                    var named=found.Where(m=>lines.Length>2 && (" "+lines[2]+" ").Contains(" "+m.Name+" ")).ToList();
                    if(named.Count==1)found=named;
                }
                if(found.Count!=1 || !item.Used.Add(found[0].Group)){item.Known=false;return;}
                var mod=found[0];bool pre=mod.Side=="Prefix";
                if(pre)item.Prefix++;else item.Suffix++;
                item.Rolls.Add((pre,line,mod));
                item.Inferred=true;
            }
        }
        internal static string Shape(string text)=>Regex.Replace(Regex.Replace(text,@"\([^)]*\)",""),@"[^a-zA-Z%]","").ToLowerInvariant();
    }

    sealed class CraftItem
    {
        public string Base,Type,Rarity;
        public int Level,Prefix,Suffix;
        public bool Standard,Known,Locked,Inferred;
        public int Limit=>Rarity=="Normal"?0:Rarity=="Magic"?1:3;
        public bool CanPlan=>Standard && Known && !Locked;
        public readonly HashSet<string> Used=new HashSet<string>();
        public readonly List<CraftMod> Pool=new List<CraftMod>();
        public readonly List<(bool pre,string line,CraftMod mod)> Rolls=new List<(bool,string,CraftMod)>();
        public readonly List<(string name,CraftMod mod)> Options=new List<(string,CraftMod)>();
        public IEnumerable<CraftMod> Available=>Pool.Where(m=>!Used.Contains(m.Group) && (m.Side=="Prefix"?Prefix:Suffix)<3);
        public string Next=>!CanPlan?null:Rarity=="Normal"?"Orb of Transmutation":Rarity=="Magic"?(Prefix+Suffix==1?"Orb of Augmentation":"Regal Orb"):Prefix+Suffix<6?"Exalted Orb":null;
        public IEnumerable<CraftMod> Legal(string orb)=>Available.Where(m=>orb!="Orb of Augmentation" || (m.Side=="Prefix"?Prefix:Suffix)==0);
        public bool Meets(CraftMod m,CraftMod target)=>m.Group==target.Group && m.Side==target.Side && m.Tier<=target.Tier &&
            (m.Id==target.Id || !string.IsNullOrEmpty(m.Hash) && m.Hash==target.Hash);
        public string Recipe(string orb,CraftMod target)=>string.Join("|",Base,Level,Rarity,orb,Prefix,Suffix,target.Id,
            string.Join(",",Legal(orb).Select(m=>m.Id).OrderBy(x=>x,StringComparer.Ordinal)));
        public CraftMod Addition(CraftItem after,string orb)
        {
            if(!CanPlan || !after.CanPlan || Base!=after.Base || Level!=after.Level || after.Rolls.Count!=Rolls.Count+1 ||
                after.Rarity!=(orb=="Orb of Transmutation" || orb=="Orb of Augmentation"?"Magic":"Rare") ||
                Rolls.Any(r=>!after.Rolls.Any(a=>a.mod.Id==r.mod.Id && a.line==r.line))) return null;
            var added=after.Rolls.FirstOrDefault(a=>!Used.Contains(a.mod.Group)).mod;
            return added!=null && Legal(orb).Any(m=>m.Id==added.Id)?added:null;
        }
        public static int Priority(string s,int focus)
        {
            bool Has(string pattern)=>Regex.IsMatch(s,pattern,RegexOptions.IgnoreCase);
            if(focus==1 && Has("minion|allies in your presence|spirit")) return 5;
            if(focus==2 && Has("physical damage|attack speed|critical hit|added .* damage|level of .*skills")) return 5;
            if(focus==3 && Has("energy shield|evasion|armour|maximum life|resistance|block")) return 5;
            if(Has("movement speed|level of .*skills|chaos resistance|spirit"))return 4;
            if(Has("maximum life|resistance|energy shield|attack speed|physical damage|rarity of items"))return 3;
            if(Has("strength|dexterity|intelligence|critical|evasion|armour"))return 2;
            return 1;
        }
    }
    sealed class CraftDeal
    {
        public string League{get;set;}
        public string Item{get;set;}
        public string Step{get;set;}
        public string Date{get;set;}
        public string Id{get;set;}
        public double Cost{get;set;}
        public double? Sale{get;set;}
        public double? Expected{get;set;}
        public string Base{get;set;}

        public string Recipe{get;set;}
        public int Hits{get;set;}
        public int Trials{get;set;}
        public double? FloorProfit{get;set;}
        public static (double low,double high) Interval(int hits,int n)
        {
            if(n<=0 || hits<0 || hits>n)throw new ArgumentOutOfRangeException();
            const double z=1.95996398454;
            double p=(double)hits/n, center=hits+z*z/2, delta=z*Math.Sqrt(n*p*(1-p)+z*z/4);
            return (hits==0?0:100*(center-delta)/(n+z*z),hits==n?100:100*(center+delta)/(n+z*z));
        }
        public static double AtLeastOne(double chance,int n)=>100*(1-Math.Pow(1-chance/100,n));
        public static double Risk(double win,double loss,double chance,double capital)=>
            (win<capital?chance:0)+(loss<capital?100-chance:0);
        public static double Profit(double success,double fail,double probability,double cost)=>fail+(success-fail)*probability/100-cost;
    }
}
