using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    partial class PanelWindow
    {
        List<CraftRoute> routes;
        bool routeBusy,routeDetails;
        int routeId;
        double? sellNow;
        string routeNote;
        DateTime routeTime;
        void ResetRoutes()
        {
            routeId++;routes=null;routeBusy=false;routeNote=null;sellNow=null;routeDetails=false;
        }
        FrameworkElement OrbArt(string name,int size)=>Icons.Priced(new Price{Name=name,Type=name.Contains("Essence")?"Essences":"Currency"},size);
        string ShortEx(double value)=>value.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+" ex";
        void EnsureInspected()
        {
            if(craftItem!=null || craftData==null || craftText==null)return;
            if(craftRarity=="Magic" && !craftData.Bases.ContainsKey(craftBase))
                craftBase=craftData.Bases.Keys.Where(x=>(" "+craftName+" ").IndexOf(" "+x+" ",StringComparison.OrdinalIgnoreCase)>=0).OrderByDescending(x=>x.Length).FirstOrDefault()??craftBase;
            craftItem=craftData.Inspect(craftText,craftBase,craftRarity);
        }
        Task routeTask;
        void CompareRoutes(){if(!routeBusy)routeTask=RunRoutes(null,null);}
        internal async Task AdviseDrop(string text,SaleSignal market,double? current,Func<bool> alive,CompareWindow popup)
        {
            bool Active()=>alive() && craftText==text && craftLeague==app.League && app.Prices.Enabled;
            if(!Active())return;
            try
            {
                popup.SetAdvice(text,market,null,null,false,market?.Reliable==true && current.HasValue);
                if(market==null || market.Partial || market.Spread || market.Sellers<4)return;
                if(craftData==null)
                {
                    if(!craftLoading)LoadCraft();
                    await craftLoadTask;
                }
                if(!Active())return;
                EnsureInspected();
                var it=craftItem;
                if(it==null || !it.CanPlan || it.Next==null || !current.HasValue)
                {
                    popup.SetAdvice(text,market,null,null,it!=null && it.CanPlan && it.Next==null,false);
                    return;
                }
                // Debounce quick copies so that inspecting the next drop takes priority.
                await Task.Delay(250);
                if(!Active())return;
                if(!routeBusy && (routes==null || DateTime.UtcNow-routeTime>TimeSpan.FromMinutes(5) || !routes.Any(r=>r.Coverage>0)))
                    routeTask=RunRoutes(Active,current);
                if(routeBusy && routeTask!=null)await routeTask;
                if(!Active() || it!=craftItem)return;
                var best=routes?.Where(r=>r.Cost.HasValue).OrderByDescending(r=>r.LiquidMargin(current.Value)).FirstOrDefault();
                double? net=best?.LiquidMargin(current.Value);
                popup.SetAdvice(text,market,net>0?best:null,net,false,false);
            }
            catch(Exception e)
            {
                Log.Write("drop: "+e.Message);
                if(Active())popup.SetAdvice(text,market,null,null,false,false);
            }
        }
        async Task RunRoutes(Func<bool> popupActive,double? knownPrice)
        {
            var it=craftItem;
            if(routeBusy || it==null || !it.CanPlan || it.Next==null || !app.Prices.Enabled)return;
            if(DateTime.UtcNow-routeTime>TimeSpan.FromMinutes(5))ResetRoutes();
            int id=++routeId;
            bool Valid()=>routeId==id && craftLeague==app.League && it==craftItem && app.Prices.Enabled && ((popupActive?.Invoke()??false) || (IsVisible && tab=="Crafting" && craftPage==0));
            routeBusy=true;routeNote=null;CraftDraw();
            try
            {
                if(routes==null)
                {
                    routeTime=DateTime.UtcNow;
                    CraftWeights weights=null;
                    try{weights=await LoadCraftWeights();}catch(Exception){}
                    if(!Valid())return;
                    var orbs=new List<string>{it.Next};
                    if(it.Rarity=="Magic" && it.Next!="Regal Orb")orbs.Add("Regal Orb");
                    orbs.AddRange(it.Options.OrderByDescending(x=>CraftItem.Priority(x.mod.Line,craftFocus)).ThenBy(x=>x.mod.Tier).Select(x=>x.name));
                    routes=orbs.Distinct().Select(orb=>CraftRoute.Create(it,orb,weights?.Chances(it,orb,true),craftFocus)).ToList();
                }
                await app.Prices.Ensure(it.Options.Count>0?new[]{"Currency","Essences"}:new[]{"Currency"});
                if(!Valid())return;
                foreach(var r in routes)r.Cost=CraftRate(r.Orb);
                double? now=knownPrice;
                var quote=knownPrice.HasValue?craftQuote:await app.Prices.Lookup(craftText,Valid,app.History,v=>now=v);
                if(!Valid())return;
                sellNow=now;craftQuote=quote;
                if(!now.HasValue){routeNote=Local("Sin precio fiable para vender hoy.","No reliable sell-now quote.");return;}
                var existing=new List<object>();
                if(it.Rarity!="Normal")
                {
                    var parsed=await app.Engine.Call("tradeFilters",new Dictionary<string,object>{{"text",craftText}});
                    if(!Valid())return;
                    var explicitMods=parsed["mods"].Where(m=>m["kind"].Text=="explicit").ToArray();
                    if(parsed["unsupported"].Count!=0 || explicitMods.Length<it.Rolls.Count || explicitMods.Any(m=>m["ids"].Count!=1))
                    {routeNote=Local("Faltan afijos para comparar.","Incomplete affix match.");return;}
                    foreach(var m in explicitMods)
                        existing.Add(new {kind="explicit",ids=m["ids"].Select(x=>x.Text).ToArray(),value=m["value"].Number,invert=m["invert"].True});
                }
                int budget=popupActive==null?4:1;
                foreach(var family in routes.Where(r=>popupActive==null && r.Cost.HasValue && !r.ReferenceChecked && !r.Orb.Contains("Essence") && r.Batches.Count>0).GroupBy(r=>r.Rarity))
                {
                    if(MarketQuote.Cooling || !Valid())break;
                    var baseline=Json.Read(Json.Write(new {mods=existing.ToArray(),craftTarget=true,craftBatch=true,craftLevel=it.Level}));
                    double? reference=null;
                    await MarketQuote.Check(craftLeague,craftBase,family.Key,Valid,baseline,
                        c=>c=="divine"?CraftRate("Divine Orb"):c=="chaos"?CraftRate("Chaos Orb"):null,v=>reference=v);
                    if(!Valid())return;
                    budget--;
                    foreach(var r in family){r.Reference=reference;r.ReferenceChecked=reference.HasValue || !MarketQuote.Cooling;}
                    CraftDraw();
                }
                var work=routes.Where(r=>r.Cost.HasValue).SelectMany(r=>r.Batches.Select((b,i)=>(r,b,i)))
                    .Where(x=>!x.b.Checked).OrderBy(x=>x.i).ThenBy(x=>x.r.Orb.Contains("Essence")).ThenByDescending(x=>x.b.Percent).Take(budget).ToArray();
                foreach(var x in work)
                {
                    if(!Valid() || MarketQuote.Cooling)break;
                    var outcomes=x.b.Bands.Select(b=>new {hash=b.Mod.Hash,min=b.Low,max=b.High}).ToArray();
                    var details=Json.Read(Json.Write(new {mods=existing.ToArray(),craftTarget=true,craftBatch=true,craftLevel=it.Level,backgroundCraft=popupActive!=null,outcomes}));
                    double? value=null;SaleSignal outcome=null;
                    string answer=await MarketQuote.Check(craftLeague,craftBase,x.r.Rarity,Valid,details,
                        c=>c=="divine"?CraftRate("Divine Orb"):c=="chaos"?CraftRate("Chaos Orb"):null,v=>value=v,null,read=>outcome=read);
                    if(!Valid())return;
                    if(answer==null)break;
                    if(!value.HasValue && MarketQuote.Cooling){routeNote=answer;break;}
                    x.b.Price=value;x.b.Sale=outcome;x.b.Checked=true;CraftDraw();
                }
                if(MarketQuote.Cooling)routeNote=MarketQuote.WaitReason(DateTime.UtcNow);
                else if(!routes.Any(r=>r.Coverage>0))routeNote=Local("Aún sin resultados con precios fiables.","No reliable outcome prices yet.");
            }
            catch(Exception ex){if(Valid()){Log.Write("craft routes: "+ex.Message);routeNote=Local("No se pudo completar la comparación.","Comparison incomplete.");}}
            finally{if(id==routeId){routeBusy=false;CraftDraw();}}
        }
        void DrawRoutes(CraftItem it)
        {
            if(!app.Prices.Enabled){CLine(Local("Activá precios para comparar orbes.","Enable prices to compare orbs."));return;}
            if(routes==null && !routeBusy && routeNote==null)
            {
                var token=routeId;
                Dispatcher.BeginInvoke(new Action(()=>{if(token==routeId && IsVisible && tab=="Crafting" && craftPage==0 && routes==null && !routeBusy)CompareRoutes();}));
            }
            var ordered=routes?.OrderByDescending(r=>r.Margin(sellNow)>0).ThenByDescending(r=>r.Estimate(sellNow)).ToList()??new List<CraftRoute>();
            var best=ordered.FirstOrDefault();
            bool positive=best?.Margin(sellNow)>0;
            bool complete=ordered.Count>0 && ordered.All(r=>r.Coverage>=99.999 && r.Cost.HasValue);
            bool preferSale=ordered.Count>0 && ordered.All(r=>(r.Reference.HasValue || r.Coverage>=99.999) && r.Coverage>0 && r.Estimate(sellNow)<=0);
            bool pending=ordered.Any(r=>r.Cost.HasValue && r.Batches.Any(b=>!b.Checked));
            var title=positive?Local("Con margen · ","Positive · ")+best.Orb:
                routeBusy?Local("Comparando orbes…","Comparing orbs…"):complete && sellNow.HasValue?Local("Vender ahora","Sell now"):
                preferSale && sellNow.HasValue?Local("Vender · estimación parcial","Sell · partial estimate"):
                Local("Esperar · faltan precios","Wait · incomplete prices");
            var headline=Ui.Text(title,positive?"Good":"Gold",16,true);
            headline.TextWrapping=TextWrapping.Wrap;
            body.Children.Add(Ui.Rule(5));
            body.Children.Add(Ui.Row(positive?Ui.Beside(OrbArt(best.Orb,34),headline):headline,
                Ui.Text(sellNow.HasValue?Local("Venta ","Sell ")+ShortEx(sellNow.Value):"—","Text",14)));
            foreach(var r in ordered.Take(routeDetails?ordered.Count:3))
            {
                var delta=r.Estimate(sellNow);
                var stack=new StackPanel();
                var label=Ui.Text(r.Orb,"Text",13);label.TextWrapping=TextWrapping.Wrap;
                stack.Children.Add(label);
                var stats=(r.Cost.HasValue?ShortEx(r.Cost.Value):"—")+"    "+Local("Tasado ","Priced ")+r.Coverage.ToString("0.#")+"%";
                if(sellNow.HasValue && delta.HasValue)stats+="    "+Local("Con margen ","Profitable ")+r.ProfitChance(sellNow.Value).ToString("0.#")+"%";
                stack.Children.Add(Ui.Text(stats,"Soft",12));
                string net=delta.HasValue?(r.Coverage<99.999?"≈ ":"")+(delta>0?"+":"")+ShortEx(delta.Value):"—";
                var row=Ui.Row(Ui.Beside(OrbArt(r.Orb,32),stack),Ui.Text(net,r.Margin(sellNow)>0?"Good":"Gold",15));
                row.ToolTip=(r.Reference.HasValue?Local("Referencia ","Reference ")+ShortEx(r.Reference.Value)+"\n":"")+string.Join("\n",r.Batches.Where(b=>b.Price.HasValue).Select(b=>ShortEx(b.Price.Value)+" · "+string.Join(", ",b.Bands.Select(a=>a.Mod.Line))));
                body.Children.Add(row);
            }
            if(ordered.Count>0 && ordered.Any(r=>r.Reference.HasValue))CLine(string.Join("   ·   ",ordered.Where(r=>r.Reference.HasValue).Select(r=>r.Rarity+" ≈ "+ShortEx(r.Reference.Value)).Distinct()));
            if(ordered.Count>0)CLine(Local("Margen por intento · lo no tasado usa la referencia de la rareza o 0 si falta.","Per attempt · unpriced outcomes use rarity reference or 0 if missing."));
            if(routeNote!=null)CLine(routeNote,"Gold");
            var buttons=new WrapPanel();
            var more=Ui.Button(routeBusy?Local("Consultando…","Checking…"):pending?Local("Ampliar cobertura","Price more"):Local("Comparar orbes","Compare orbs"),()=>{
                if(!pending)ResetRoutes();CompareRoutes();},true);
            more.IsEnabled=!routeBusy;buttons.Children.Add(more);
            if(ordered.Count>3)buttons.Children.Add(Ui.Button(routeDetails?Local("Resumir","Collapse"):Local("Ver todos","Show all")+" · "+ordered.Count,()=>{routeDetails=!routeDetails;Draw();},true));
            body.Children.Add(buttons);body.Children.Add(Ui.Rule(5));
        }
    }
}
