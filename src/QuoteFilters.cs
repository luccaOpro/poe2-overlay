using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PobOverlay
{
    static partial class MarketQuote
    {
        // Parse only public item properties, never notes, account names or clipboard text in a request.
        internal static Node Header(string text,string itemClass,string name)
        {
            var lines=text.Replace("\r","").Split('\n');
            string category=itemClass.ToLowerInvariant() switch {
                "crossbows"=>"weapon.crossbow","bows"=>"weapon.bow","helmets"=>"armour.helmet",
                "body armours"=>"armour.chest","gloves"=>"armour.gloves","boots"=>"armour.boots",
                "rings"=>"accessory.ring","amulets"=>"accessory.amulet","belts"=>"accessory.belt",
                _=>null };
            var defences=new Dictionary<string,double>();
            double speed=0,damage=0;
            int ilvl=0;
            foreach(var line in lines)
            {
                int split=line.IndexOf(':');
                if(split<0)continue;
                string key=line.Substring(0,split), value=line.Substring(split+1).Trim().Replace(",","");
                if(key=="Item Level")int.TryParse(value,out ilvl);
                if(key=="Physical Damage" || key=="Elemental Damage" || key=="Chaos Damage")
                {
                    foreach(Match range in Regex.Matches(value,@"(\d+)\s*(?:-|to)\s*(\d+)"))
                        if(double.TryParse(range.Groups[1].Value,out var low) && double.TryParse(range.Groups[2].Value,out var high))
                            damage+=(low+high)/2;
                }
                if(!double.TryParse(value.Split(' ')[0],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double number) || number<=0)continue;
                if(key=="Attacks per Second")speed=number;
                if(key=="Evasion Rating")defences["ev"]=number;
                if(key=="Armour")defences["ar"]=number;
                if(key=="Energy Shield")defences["es"]=number;
            }
            if(speed>0 && damage>0)defences["dps"]=Math.Round(speed*damage,2);
            return Json.Read(Json.Write(new {name,category,craftLevel=ilvl,corrupted=lines.Contains("Corrupted"),
                defences=defences.Select(x=>new{id=x.Key,value=x.Value}).ToArray()}));
        }

        static string EquipmentBody(string basis,string rarity,Node details)
        {
            var unique=rarity=="Unique";
            var type=new Dictionary<string,object>();
            if(!unique) type["rarity"]=new{option="normal"};
            if(details?["category"].Text.Length>0) type["category"]=new {option=details["category"].Text};
            if(!unique && details?["craftLevel"].Int>0)type["ilvl"]=new{min=details["craftLevel"].Int};
            var filters=new Dictionary<string,object>{
                ["type_filters"]=new{filters=type},
                ["misc_filters"]=new{filters=new{identified=new{option="true"},corrupted=new{option=details?["corrupted"].True==true?"true":"false"}}}
            };
            var equipment=new Dictionary<string,object>();
            if(details!=null)foreach(var d in details["defences"])
                equipment[d["id"].Text]=new{min=d["value"].Number};
            if(equipment.Count>0)filters["equipment_filters"]=new{filters=equipment};
            var query=new Dictionary<string,object>{
                ["status"]=new{option="securable"},["type"]=basis,["filters"]=filters,
                ["stats"]=new[]{new{type="and",filters=Array.Empty<object>()}}
            };
            if(unique)
            {
                if(string.IsNullOrWhiteSpace(details?["name"].Text))return null;
                query["name"]=details["name"].Text;
            }
            return Json.Write(new{query,sort=new{price="asc"}});
        }

        static double Priority(Node mod)
        {
            var text=mod["text"].Text;
            double value=Math.Abs(mod["value"].Number??0);
            double typical=Regex.IsMatch(text,"maximum Life|Evasion Rating|Armour",RegexOptions.IgnoreCase)?100:
                Regex.IsMatch(text,"level of .*skills",RegexOptions.IgnoreCase)?2:35;
            return CraftItem.Priority(text,0)+Math.Min(1.5,value/typical);
        }

        static int Similarity(Node item,Node[] mods)
        {
            int score=0;
            foreach(var mod in mods)
            {
                string id=mod["ids"].First().Text;
                var match=item["explicitMods"].FirstOrDefault(m=>m["hash"].Text==id || m["hash"].Text=="stat."+id);
                if(match==null)continue;
                score+=2;
                var numbers=Regex.Matches(match["description"].Text,@"[-+]?\d+(?:\.\d+)?");
                if(mod["value"].Number is double roll && numbers.Count==1 &&
                    double.TryParse(numbers[0].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value) &&
                    Math.Abs(value-(mod["invert"].True?-roll:roll))<=Math.Abs(roll)*.25)score++;
            }
            return score;
        }

        static bool MatchesRoll(Node item,Node filter)
        {
            string id=filter["id"].Text;
            var mods = id.StartsWith("implicit.",StringComparison.Ordinal) ? "implicitMods" : "explicitMods";
            return item[mods].Any(mod=>{
                string hash=mod["hash"].Text;
                if(hash!=id && hash!="stat."+id)return false;
                var min=filter["value"]["min"].Number;
                var max=filter["value"]["max"].Number;
                if(!min.HasValue && !max.HasValue)return true;
                var numbers=Regex.Matches(mod["description"].Text,@"[-+]?\d+(?:\.\d+)?");
                return numbers.Count==1 && double.TryParse(numbers[0].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)
                    && (!min.HasValue || value>=min) && (!max.HasValue || value<=max);
            });
        }
    }
}
