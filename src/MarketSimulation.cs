using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace PobOverlay
{
    static class GearSummary
    {
        public static string Delta(double? value,string suffix="%") =>
            value.HasValue ? value.Value.ToString("+0.##;-0.##;0")+suffix : "—";

        public static IEnumerable<string> Lines(Node change)
        {
            bool en=Lang.English;
            string Value(string field,string suffix="%")
            {
                var v=change[field].Number;
                return (v>0?"^x86DCA3":v<0?"^xFA8484":"^xC2BBB0")+Delta(v,suffix);
            }
            yield return (en?"^xE0CCA1Damage ":"^xE0CCA1Daño ")+Value("dpsPct")+
                (en?"   ^xE0CCA1Survival ":"   ^xE0CCA1Supervivencia ")+Value("ehpPct");
            var effects=new Dictionary<string,string>{{"Freeze","congelación"},{"Shock","electrocución"},{"Chill","enfriamiento"},
                {"Ignite","ignición"},{"Poison","veneno"},{"Bleed","sangrado"},{"Stun","aturdimiento"}};
            var utility=change["utility"].Select(x=>{
                string effect=x["effect"].Text;
                return Delta(x["points"].Number," pp ")+(en?effect:effects.TryGetValue(effect,out var es)?es:effect);
            }).ToArray();
            yield return (en?"^xE0CCA1Mobility ":"^xE0CCA1Movilidad ")+Value("movePoints"," pp")+
                (en?"   ^xE0CCA1Utility ":"   ^xE0CCA1Utilidad ")+(utility.Length==0?"^8—":"");
            foreach (var line in utility) yield return "^xD8D5CA"+(en?"Avoid ":"Evitar ")+line;
        }
    }

    partial class TradeView
    {
        sealed class Simulation
        {
            public int Version, Order;
            public string Slot, League, CurrentLeague, Status, SearchId, Key;
            public List<MarketResult> Results=new List<MarketResult>();
            public MarketResult Expanded;
        }
        Simulation simulation;
        static string TrMarket(string es,string en)=>Lang.English?en:es;

        async Task Simulate(string command,Dictionary<string,object> args,string customLeague)
        {
            var run=simulation=new Simulation { Slot=slot,Key=app.ComparisonKey,Version=app.StateVersion,CurrentLeague=app.League,
                League=customLeague==""?app.League:customLeague,Status=TrMarket("Preparando filtros…","Preparing filters…") };
            bool Valid()=>simulation==run && run.Key==app.ComparisonKey && slot==run.Slot && run.Version==app.StateVersion && run.CurrentLeague==app.League && section=="Buscar";
            redraw();
            try
            {
                if (WeightArgs().Count == 0) { run.Status=TrMarket("Elegí al menos un peso.","Select at least one weight."); return; }
                args["simulate"]=true;
                var query=(await app.Engine.Call(command,args))["query"].Text;
                if(!Valid()) return;
                run.Status=TrMarket("Buscando anuncios…","Finding listings…");
                redraw();
                var (batch,message)=await MarketQuote.Candidates(run.League,query,Valid);
                if(!Valid()) return;
                if(batch==null){run.Status=message;return;}
                run.SearchId=batch.SearchId;
                if(batch.Requested==0){run.Status=TrMarket("Sin anuncios con estos filtros","No matching listings");return;}
                var coins=batch.Items.Select(i=>i.Price.Coin).Distinct().Count();
                var types=new[]{"Currency"};
                if(coins>1 && run.League==app.League && app.Settings.Prices)
                {
                    try { await app.Prices.Ensure("Currency"); }
                    catch(Exception) { /* Still show original asks. */ }
                }
                var at=app.Prices.OldestAt(types,out bool offline);
                bool fresh=app.Settings.Prices && run.League==app.League && at.HasValue && !offline && DateTime.Now-at.Value<TimeSpan.FromHours(1);
                int n=0;
                foreach(var item in batch.Items)
                {
                    if(!Valid()) return;
                    run.Status=TrMarket("Probando en PoB ","Testing in PoB ")+(++n)+"/"+batch.Items.Length;
                    redraw();
                    var input=app.CompareArgs(item.Text);
                    if(args.TryGetValue("weights",out var weights)) input["weights"]=weights;
                    var result=await app.Engine.Call("compare",input);
                    if(!Valid()) return;
                    if (result["fallback"].True) { run.Status=TrMarket("Revisá los pesos y repetí la búsqueda.","Check weights and try again."); return; }
                    var change=result["results"].FirstOrDefault(x=>x["slot"].Text==run.Slot && !x["equipped"].True && x["score"].Number.HasValue);
                    if(change==null || !result["recognized"].True) continue;
                    double? rate=coins==1 || item.Price.Coin=="exalted" ? 1.0 : fresh ? app.Prices.Peek(item.Price.Name,types)?.Ex : null;
                    run.Results.Add(new MarketResult { Item=item,Change=change,Cost=rate>0?rate*item.Price.Amount:null });
                }
                run.Status=run.Results.Count+"/"+batch.Requested+TrMarket(" simulados · "," tested · ")+
                    run.Results.Count(r=>r.Gain>0)+TrMarket(" mejoras"," upgrades")+(message==null?"":" · "+message);
                if(batch.Reduced) run.Status+=TrMarket(" · Preselección por afijos"," · Mod shortlist");
                if(run.Results.Any(r=>!r.Cost.HasValue)) run.Status+=TrMarket(" · Sin conversión al final"," · Unconverted prices last");
            }
            catch(Exception e)
            {
                run.Status=TrMarket("Simulación incompleta · ","Incomplete test · ")+e.Message;
            }
        }

        bool DrawSimulation(StackPanel body,Border rail)
        {
            var run=simulation;
            if(run==null) return false;
            if(section!="Buscar" || run.Key!=app.ComparisonKey || run.Slot!=slot || run.Version!=app.StateVersion || run.CurrentLeague!=app.League)
            { simulation=null;return false; }
            var back=Ui.Button(TrMarket("Volver a filtros","Back to filters"),()=>{simulation=null;redraw();});

            body.Children.Add(Ui.Title(Names.Slot(slot)+" · "+run.League,"Gold"));
            body.Children.Add(Ui.Text(run.Status??"","Soft"));
            if(!searching && run.SearchId!=null)
            {
                rail.Child=Ui.Row(back,Ui.Button(TrMarket("Ver anuncios","View listings"),()=>{
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        "https://www.pathofexile.com/trade2/search/poe2/"+Uri.EscapeDataString(run.League)+"/"+run.SearchId){UseShellExecute=true}); }
                    catch(Exception e){app.TradeStatus(e.Message);}
                }));
            }
            else rail.Child=back;
            if(run.Results.Count==0) return true;
            var labels=Lang.English?new[]{"Gain / price","Gain","Price"}:new[]{"Mejora / precio","Mejora","Precio"};
            body.Children.Add(Ui.Menu(labels[run.Order],labels,i=>{run.Order=i;redraw();}));
            body.Children.Add(Ui.Chip("No bajar resistencias", protect, () => { protect = !protect; redraw(); }));
            var visible = MarketResult.Filter(run.Results, protect).ToList();
            if (visible.Count < run.Results.Count) body.Children.Add(Ui.Text(TrMarket("Ocultos por resistencias o datos incompletos · ","Hidden due to resistances or missing data · ") + (run.Results.Count - visible.Count), "Soft"));
            foreach(var row in MarketResult.Sort(visible,run.Order))
            {
                var item=row.Item;
                var price=item.Price;
                var change=row.Change;
                body.Children.Add(Ui.Rule(5));
                var title=Ui.Button(item.Name,()=>{run.Expanded=run.Expanded==row?null:row;redraw();});
                title.ToolTip=item.Text;
                var cost=Ui.Beside(app.Settings.Icons?Icons.Priced(new Price{Name=price.Name,Type="Currency"},21):null,Ui.Text(price.Label,"Gold",14));
                body.Children.Add(Ui.Row(Ui.Beside(app.Settings.Icons?Icons.Item(item.Name,item.Base,item.Rarity,28):null,title),cost));
                var gain=Ui.Text(GearSummary.Delta(row.Gain," pts"),row.Gain>0?"Good":row.Gain<0?"Bad":"Soft",14,true);
                body.Children.Add(Ui.Row(Ui.Text("DPS "+GearSummary.Delta(change["dpsPct"].Number)+"   EHP "+GearSummary.Delta(change["ehpPct"].Number)+
                    "   "+TrMarket("Mov. ","Move ")+GearSummary.Delta(change["movePoints"].Number," pp"),"Text"),gain));
                var position = OfferPosition.Read(change);
                if (!position.Safe) body.Children.Add(Ui.Text(position.Warning, "Bad", 12));
                if(run.Expanded==row)
                {
                    body.Children.Add(Ui.Text(item.Text,"Soft"));
                    body.Children.Add(Ui.Text(TrMarket("Vida ","Life ")+GearSummary.Delta(change["lifePct"].Number)+"   ES "+GearSummary.Delta(change["esPct"].Number)));
                }
            }
            return true;
        }
    }
}
