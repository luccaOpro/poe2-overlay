using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PobOverlay
{
    partial class PanelWindow
    {
        // Compare one recipe per request. Never poll the market on a timer.
        readonly Dictionary<string,(DateTime date,string description,double? minimum)> craftFindings=
            new Dictionary<string,(DateTime,string,double?)>();
        string craftDiscovery;
        bool checkingCraft;
        void DiscoverCraft()
        {
            if(craftData==null && craftError==null && !craftLoading)LoadCraft();
            if(craftData==null || !app.Prices.Enabled)return;
            var presets=new[]{
                ("Amethyst Ring","IncreasedLife"),("Gold Ring","IncreasedLife"),
                ("Heavy Belt","IncreasedLife"),("Sleek Jacket","IncreasedLife"),
                ("Rattling Sceptre","Minion"),("Amber Amulet","Minion"),
                ("Luxurious Slippers","Movement Speed")};
            var recipes=presets.Select(p=>{
                var it=craftData.Inspect("Item Level: 80",p.Item1,"Normal");
                var mod=it.Pool.Where(m=>m.Hash!="" && (p.Item2=="Minion" ? m.Line.IndexOf("Level of all Minion Skills",StringComparison.OrdinalIgnoreCase)>=0 :
                    m.Group==p.Item2 || m.Line.Contains(p.Item2))).OrderBy(m=>m.Tier).ThenByDescending(m=>m.Level).FirstOrDefault();
                return (it,mod);
            }).Where(p=>p.mod?.TargetMin!=null && p.it.CanPlan).ToArray();
            if(recipes.Length==0)return;
            var names=recipes.Select(x=>x.it.Base).ToArray();
            if(!names.Contains(craftDiscovery))craftDiscovery=names[0];
            var chosen=recipes.First(x=>x.it.Base==craftDiscovery);
            body.Children.Add(Ui.Menu(craftDiscovery,names,i=>{craftDiscovery=names[i];Draw();}));
            CLine("ilvl 80+    ·    "+chosen.mod.Label,"Text");
            string key=app.League+"|"+craftDiscovery;
            var quote=Ui.Button(checkingCraft?Local("Consultando…","Checking…"):Local("Comparar base y mágico","Compare normal and magic"),()=>CheckOpportunity(chosen.it,chosen.mod));
            quote.IsEnabled=!checkingCraft;
            body.Children.Add(quote);
            CLine(Local("Un intento con Orb of Transmutation. Estimación con anuncios, suponiendo que el fallo no se vende.","One Orb of Transmutation. Asking prices, assuming no resale after failure."));
            foreach(var row in craftFindings.Where(pair=>pair.Key.StartsWith(app.League+"|",StringComparison.Ordinal) && DateTime.UtcNow-pair.Value.date<TimeSpan.FromMinutes(5)).OrderBy(pair=>pair.Value.minimum??double.MaxValue))
            {
                string basis=row.Key.Substring(app.League.Length+1);
                CLine(basis+" · "+row.Value.description,row.Value.minimum.HasValue?"Gold":"Soft");
                if(row.Key==key)
                    body.Children.Add(Ui.Button(Local("Buscar base ilvl 80+","Find ilvl 80+ base"),()=>{
                        try{Trade.Open(Json.Write(new {type=basis,status=new {option="securable"},filters=new {type_filters=new {filters=new {rarity=new {option="normal"}}},misc_filters=new {filters=new {ilvl=new {min=80},corrupted=new {option="false"}}}},stats=new object[0]}),app.League);}
                        catch(Exception e){Status(e.Message);}
                    },true));
            }
            CHead(Local("Mis escenarios","My scenarios"));
        }
        async void CheckOpportunity(CraftItem it,CraftMod mod)
        {
            if(checkingCraft)return;
            var league=app.League;
            string key=league+"|"+it.Base;
            bool Valid()=>app.League==league && app.Prices.Enabled && tab=="Crafting" && craftPage==3;
            checkingCraft=true;CraftDraw();
            try
            {
                await app.Prices.Ensure("Currency");
                if(!Valid())return;
                double? rate(string c)=>c=="divine"?CraftRate("Divine Orb"):c=="chaos"?CraftRate("Chaos Orb"):null;
                double? normal=null,magic=null;
                string first=await MarketQuote.Check(league,it.Base,"Normal",Valid,Json.Read("{\"craftLevel\":80}"),rate,v=>normal=v);
                if(!Valid())return;
                var mods=new[]{new {kind="explicit",ids=new[]{"explicit.stat_"+mod.Hash},value=mod.TargetMin,craftMinimum=true}};
                string second=await MarketQuote.Check(league,it.Base,"Magic",Valid,Json.Read(Json.Write(new {mods,craftLevel=80,craftTarget=true})),rate,v=>magic=v);
                if(!Valid())return;
                double? cost=CraftRate("Orb of Transmutation");
                double? minimum=magic>0 && normal>0 && cost>0?100*(normal+cost)/magic:null;
                string result=minimum.HasValue?CraftUnit(normal.Value)+" + "+CraftUnit(cost.Value)+" → "+CraftUnit(magic.Value)+
                    (minimum>100?Local(" · no cubre el costo"," · below cost"):Local(" · equilibrio "," · break-even ")+CF(Math.Round(minimum.Value,2))+"%"):
                    first+"\n"+second+Local("\nSin datos fiables para calcular margen.","\nInsufficient reliable data for margin.");
                try
                {
                    var table=await LoadCraftWeights();
                    if(!Valid())return;
                    var weights=table.Chances(it,it.Next);
                    if(weights!=null && weights.TryGetValue(mod.Id,out double chance))
                    {
                        result+="\nCraft of Exile · "+CF(chance)+"%";
                        if(minimum.HasValue)
                            result+="   Δ "+CraftUnit(CraftDeal.Profit(magic.Value,0,chance,normal.Value+cost.Value));
                    }
                }
                catch(Exception){result+=Local("\nSin pesos disponibles.","\nWeights unavailable.");}
                if(minimum.HasValue)
                {
                    var recipe=it.Recipe(it.Next,mod);
                    var sample=craftBook.FirstOrDefault(x=>x.League==league && x.Recipe==recipe);
                    if(sample!=null && sample.Trials>0)
                    {
                        var interval=CraftDeal.Interval(sample.Hits,sample.Trials);
                        double margin(double p)=>CraftDeal.Profit(magic.Value,0,p,normal.Value+cost.Value);
                        result+="\n"+Local("Muestra ilvl 80 · ","ilvl 80 sample · ")+sample.Hits+"/"+sample.Trials+
                            "   Δ "+CraftUnit(margin(100.0*sample.Hits/sample.Trials))+"   95% "+CraftUnit(margin(interval.low))+" … "+CraftUnit(margin(interval.high));
                    }
                }
                craftFindings[key]=(DateTime.UtcNow,result,minimum);
            }
            catch(Exception){craftFindings[key]=(DateTime.UtcNow,Local("Consulta fallida","Lookup failed"),null);}
            finally{checkingCraft=false;CraftDraw();}
        }
    }
}
