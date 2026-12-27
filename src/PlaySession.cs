using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PobOverlay
{
    static class MapRules
    {
        public const string Dangerous="cannot regenerate|cannot leech|cannot recover|maximum resistances|resistencias máximas|no pueden recuperar|no pueden regenerar|no pueden absorber";
        public const string Warn="extra damage|critical hit|less recovery|reduced recovery|reduced effect of auras|penetrate|cursed with|daño extra|daño adicional|golpe crítico|penetración|menos recuperación|recuperación reducida|malditos con";
        public const string Worth="rarity of items|quantity of items|pack size|waystone drop|rare monsters|rareza de objetos|cantidad de objetos|tamaño de los grupos";
        public static bool IsMap(string category)
        {
            return category.StartsWith("Waystones",StringComparison.OrdinalIgnoreCase) || category.Equals("Waystone",StringComparison.OrdinalIgnoreCase)
                || category.StartsWith("Piedras de ruta",StringComparison.OrdinalIgnoreCase) || category.StartsWith("Piedras de camino",StringComparison.OrdinalIgnoreCase)
                || category.StartsWith("Piedras guía",StringComparison.OrdinalIgnoreCase);
        }
        static readonly Regex Numbers=new Regex(@"[+−-]?\d+(?:[.,]\d+)?");
        static bool Number(string text,out double value)=>double.TryParse(text.Replace(',','.').Replace('−','-'),NumberStyles.Float,CultureInfo.InvariantCulture,out value);
        public static double? Project(Node state,string key)
        {
            var current=state["summary"][key].Number;
            if(current==null || key=="chaos") return current;
            var act=state["act"];
            var end=act["options"].LastOrDefault()?["value"].Number;
            if(!end.HasValue || !act["value"].Number.HasValue) return current;
            double loss=Math.Max(0,Math.Abs(end.Value)-Math.Abs(act["value"].Number.Value));
            return Math.Min(state["resistCaps"][key].Number??75,(state["resistTotals"][key].Number??current.Value)-loss);
        }
        public static int Contribution(Node item,string key)
        {
            if(item==null) return 0;
            int total=0;
            foreach(var field in new[]{"runes","implicits","explicits","enchants"})
            foreach(var mod in item[field])
            {
                var m=Regex.Match(mod.Text,@"^\+?(\d+)% to (?:all )?([a-z ,]+?) Resistances?$",RegexOptions.IgnoreCase);
                if(!m.Success || !int.TryParse(m.Groups[1].Value,out var n)) continue;
                var types=m.Groups[2].Value.ToLowerInvariant();
                if(types.Contains(key) || (key!="chaos" && types=="elemental")) total+=n;
            }
            return total;
        }
        public static bool Matches(string line,string rules)=>Matches(line,rules,out _);
        static bool Matches(string line,string rules,out bool uncertain)
        {
            uncertain=false;
            foreach (var term in (rules??"").Split('|'))
            {
                var parts=term.Trim().Split('>');
                string name=parts[0].Trim();
                if(name=="" || line.IndexOf(name,StringComparison.OrdinalIgnoreCase)<0) continue;
                if(parts.Length==1) return true;
                if(parts.Length!=2 || !Number(parts[1].Trim().TrimStart('='),out double min)){uncertain=true;continue;}
                int pos=line.IndexOf(name,StringComparison.OrdinalIgnoreCase);
                var values=Numbers.Matches(line).Cast<Match>().ToArray();
                var before=values.LastOrDefault(v=>v.Index<pos);
                var chosen=values.Length==1?values[0]:before;
                if(chosen==null || (values.Length>1 && (Regex.IsMatch(line.Substring(chosen.Index+chosen.Length,pos-chosen.Index-chosen.Length),@"[,;]|\band\b|\by\b",RegexOptions.IgnoreCase) || Regex.IsMatch(line,@"\d%?\s*[-–]\s*\d"))) || !Number(chosen.Value,out double n)){uncertain=true;continue;}
                if(n>=min) return true;
            }
            return false;
        }
        public static string Review(string text,string[] rules,bool en,Node state=null)
        {
            string T(string es,string english)=>en?english:es;
            var lines=text.Replace("\r","").Split('\n').Skip(3).Select(x=>x.Trim()).Where(x=>x.Length>0 && !x.StartsWith("----") && !x.StartsWith("{")).Distinct().ToArray();
            if(lines.Any(x=>x.Equals("Unidentified",StringComparison.OrdinalIgnoreCase) || x.Equals("Sin identificar",StringComparison.OrdinalIgnoreCase) || x.Equals("No identificado",StringComparison.OrdinalIgnoreCase))) return "^xFF766B"+T("Sin identificar · riesgo desconocido","Unidentified · risk unknown");
            var result=new List<string>();
            string[] names={ T("Peligro","Danger"), T("Atención","Warning"), T("Interés","Wanted") };
            string[] colors={ "^xFF7870","^xEDCA80","^x8ADAAF" };
            foreach(var line in lines)
            {
                for(int i=0;i<3;i++)
                {
                    if(!Matches(line,rules[i],out bool uncertain))
                    {
                        if(!uncertain) continue;
                        result.Add(colors[1]+T("Revisá el valor","Check value")+"  ^7"+line.Replace("^",""));
                        break;
                    }
                    result.Add(colors[i]+names[i]+"  ^7"+line.Replace("^",""));
                    break;
                }
            }
            if(state!=null)
            {
                var elements=new[]{"fire","cold","lightning","chaos"};
                for(int i=0;i<elements.Length;i++)
                {
                    string key=elements[i], local=new[]{"fuego","frío","rayo","caos"}[i];
                    var current=Project(state,key);
                    var cap=state["resistCaps"][key].Number??75;
                    if(!current.HasValue || current>=cap) continue;
                    var threat=lines.FirstOrDefault(line=>Regex.IsMatch(line,"("+key+"|"+local+(i<3?"|elemental":"")+")",RegexOptions.IgnoreCase)
                        && Regex.IsMatch(line,"extra|additional|penetrat|exposure|adicional|penetran|exposición|weakness|debilidad|penetración",RegexOptions.IgnoreCase)
                        && !Regex.IsMatch(line,"monsters resist|monster resistance|players gain|los jugadores obtienen",RegexOptions.IgnoreCase));
                    if(threat!=null)
                    {
                        result.RemoveAll(x=>x.StartsWith(colors[1]) && x.EndsWith("^7"+threat.Replace("^","")));
                        result.Insert(0,colors[0]+T("Riesgo · "+local,"Risk · "+key)+" "+current+" / "+cap+"%  ^7"+threat.Replace("^",""));
                    }
                }
            }
            else result.Add(colors[1]+T("Sin personaje · análisis parcial","No character · partial review"));
            bool crit=lines.Any(x=>Regex.IsMatch(x,"critical hit|critical strike|golpe crítico",RegexOptions.IgnoreCase));
            bool extra=lines.Any(x=>Regex.IsMatch(x,"extra damage|additional damage|daño extra|daño adicional",RegexOptions.IgnoreCase));
            if(crit && extra) result.Insert(0,colors[0]+T("Críticos + daño extra · riesgo de golpes fuertes","Crits + extra damage · burst risk"));
            if(result.Count==0) return "^xD8C290"+T("Sin coincidencias · revisá los afijos","No matches · check modifiers");
            return string.Join("\n",result.OrderBy(s=>Array.FindIndex(colors,c=>s.StartsWith(c,StringComparison.Ordinal))).Take(9))+(result.Count>9?"\n^7+"+(result.Count-9)+T(" más · revisá la piedra"," more · check waystone"):"");
        }
    }

    static class StashGroups
    {
        public static IEnumerable<string> Build(IEnumerable<string> terms)
        {
            string group="";
            foreach(var term in terms.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string value=Regex.Escape(term.Trim().ToLowerInvariant()).Replace(@"\ "," ");
                if(value.Length>50) continue;
                if(group.Length+1+value.Length>50 && group!=""){yield return group;group="";}
                group+=(group==""?"":"|")+value;
            }
            if(group!="") yield return group;
        }
    }

    sealed class PlaySession
    {
        static readonly Regex Area=new Regex(@"Generating level \d+ area ""([a-zA-Z0-9_]+)"" with seed (\d+)",RegexOptions.Compiled);
        string active="",last="",character="";
        readonly Dictionary<string,double> times=new Dictionary<string,double>();
        DateTime xpStart,latest,resetAt;
        public bool WaitingForBaseline { get; private set; }
        double initial,delta;
        readonly Dictionary<string,int> deaths=new Dictionary<string,int>(), returns=new Dictionary<string,int>();
        bool resync;
        public void SuspendMap(){active="";resync=true;}
        readonly List<string> visited=new List<string>();
        public IEnumerable<(string name,double seconds,int deaths,int returns)> Recent => visited.AsEnumerable().Reverse().Take(8).Select(id=>(Regex.Replace(id.Split('-')[0].Substring(3),@"(?<=[a-z])(?=[A-Z])"," "),times[id],deaths[id],returns[id]));
        public double Total=>times.Values.Sum();
        public int Maps=>times.Count;
        public bool InMap=>active!="";
        public double Current=>last!="" ? times[last] : 0;
        public double Average=>Maps>0 ? times.Values.Average() : 0;
        public double? Hourly=>!WaitingForBaseline && (latest-xpStart).TotalMinutes>=1 ? delta/(latest-xpStart).TotalHours : (double?)null;
        public double Gain=>delta;
        public double? Imported=>latest==default ? (double?)null : initial+delta;
        int observed;
        public double? Baseline=>Imported.HasValue && observed>LevelCurve.Level(Imported.Value) ? LevelCurve.Start[observed] : Imported;
        public readonly LiveProgress Live=new LiveProgress();
        public bool LiveNow=>Live.Value.HasValue && (DateTime.UtcNow-Live.Seen).TotalSeconds<7;
        public double? Experience=>LiveNow ? Live.Value : Imported;
        public double CurrentGain=>LiveNow ? Live.Value.Value-initial : delta;
        public double? Rate=>WaitingForBaseline ? null : LiveNow && (Live.Seen-xpStart).TotalMinutes>=1 ? CurrentGain/(Live.Seen-xpStart).TotalHours : Hourly;
        public void Record(string who,double? xp,DateTime stamp)
        {
            if(who!=character) { active=""; Reset();observed=0;character=who;latest=xpStart=resetAt=default;WaitingForBaseline=false;initial=delta=0; }
            if(!xp.HasValue || stamp<=latest || stamp<resetAt) return;
            Live.Clear();
            if(latest==default || WaitingForBaseline) { initial=xp.Value;xpStart=stamp;WaitingForBaseline=false; }
            delta=xp.Value-initial;latest=stamp;
        }
        public void RecordLive(double? sample,double baseline,DateTime stamp)
        {
            if(stamp<resetAt || stamp<latest || !Live.Accept(sample,baseline,stamp)) return;
            if(!WaitingForBaseline) return;
            initial=Live.Value.Value;
            latest=xpStart=stamp;
            WaitingForBaseline=false;
        }
        public void Reset()=>ResetAt(DateTime.UtcNow);
        internal void ResetAt(DateTime now)
        {
            times.Clear();deaths.Clear();returns.Clear();visited.Clear();last=active;
            if(active!="") {times[active]=0;deaths[active]=returns[active]=0;visited.Add(active);}
            resetAt=now;
            WaitingForBaseline=!LiveNow;
            if(!WaitingForBaseline) {initial=Live.Value.Value;latest=now;}
            else initial+=delta;
            Live.Clear();delta=0;xpStart=latest;
        }
        public void Enter(string line)
        {
            if(InMap && character.Length>0 && ZoneLog.IsDeath(line,character))
            {
                deaths[active]++;
                return;
            }
            if(character.Length>0 && Imported.HasValue && line.Contains("] : "))
            {
                var up=Regex.Match(line,@"\] : "+Regex.Escape(character)+@"(?: \([^()]+\))? (?:is now level|ahora es de nivel) (\d{1,3})[.!]?\s*$");
                if(up.Success && int.TryParse(up.Groups[1].Value,out int next) && next<=100 && next>LevelCurve.Level(Baseline.Value))
                {
                    observed=next;
                    Live.Clear();
                }
                return;
            }
            var match=Area.Match(line);
            if(!match.Success) return;
            var previous=resync ? last : active;
            resync=false;
            var zone=match.Groups[1].Value;
            active="";
            if(!zone.StartsWith("Map",StringComparison.Ordinal) || zone.StartsWith("MapDevice",StringComparison.Ordinal)) return;
            active=last=zone+"-"+match.Groups[2].Value;
            if(!times.ContainsKey(active)){times[active]=0;deaths[active]=returns[active]=0;}
            else if(previous!=active) returns[active]++;
            visited.Remove(active);visited.Add(active);
        }
        public void Tick(double seconds,bool playing)
        {
            if(InMap && playing && seconds>0 && seconds<10) times[active]+=seconds;
        }
        public static string Clock(double seconds)
        {
            var t=TimeSpan.FromSeconds(Math.Max(0,seconds));
            return ((int)t.TotalMinutes).ToString("00")+":"+t.Seconds.ToString("00");
        }
    }

    // Only area transitions, deaths and level notifications are retained. Start from the last zone in a bounded tail.
    sealed class ZoneLog
    {
        static readonly string[] DeathSuffixes={" has been slain."," ha muerto."};
        internal static bool IsDeath(string line,string name=null)
        {
            var message=line.TrimEnd();
            return DeathSuffixes.Any(s=>message.EndsWith(name==null?s:"] : "+name+s,StringComparison.OrdinalIgnoreCase));
        }
        long offset=-1;
        string pending="",previous="";
        public string[] Read(string path)
        {
            if(string.IsNullOrEmpty(path) || !File.Exists(path)) return Array.Empty<string>();
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            {
                bool initial=path!=previous || offset<0 || offset>f.Length || f.Length-offset>262144;
                if(initial) {previous=path; offset=Math.Max(0,f.Length-262144); pending="";}
                if(offset==f.Length) return Array.Empty<string>();
                f.Position=offset;
                byte[] data=new byte[(int)Math.Min(262144,f.Length-offset)];
                int n=f.Read(data,0,data.Length);offset+=n;
                var lines=(pending+Encoding.UTF8.GetString(data,0,n)).Split('\n');
                pending=lines.Last().Length<4096?lines.Last():"";
                var events=lines.Take(lines.Length-1).Where(x=>x.Contains("] Generating level ") || (!initial && x.Contains("] : ") && (x.Contains(" is now level ") || x.Contains(" ahora es de nivel ") || IsDeath(x)))).ToArray();
                return initial && events.Length>0 ? new[]{events.Last()} : events;
            }
        }
    }
}
