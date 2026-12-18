using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    partial class PanelWindow
    {
        string CraftUnit(double x)=>CF(x)+" ex";
        double? autoOdds,indicativeSale,automaticSale,automaticCurrent;
        string autoNote;
        System.Threading.Tasks.Task<CraftWeights> weightTask;
        DateTime weightAt;
        System.Threading.Tasks.Task<CraftWeights> LoadCraftWeights()
        {
            if(weightTask==null || DateTime.UtcNow-weightAt>TimeSpan.FromDays(1) ||
                (weightTask.IsFaulted && DateTime.UtcNow-weightAt>TimeSpan.FromMinutes(5)))
            {
                weightAt=DateTime.UtcNow;
                weightTask=System.Threading.Tasks.Task.Run(()=>CraftWeights.Load(Settings.Folder));
            }
            return weightTask;
        }
        async void AutoCraft(CraftMod selected)
        {
            var it=craftItem;
            var orb=chosenOrb;
            int version=++craftVersion;
            bool Valid()=>version==craftVersion && app.Prices.Enabled && craftLeague==app.League && it==craftItem && orb==chosenOrb;
            craftPage=1;scroll.ScrollToTop();
            automaticSale=automaticCurrent=indicativeSale=null;craftTarget=selected;autoOdds=null;craftTargetNote=null;
            craftHits=craftTrials=craftChance=craftSuccess=craftCost="";craftRuns="1";craftDiscount="0";craftFail="0";
            autoNote=Local("Calculando el primer intento…","Checking the first attempt…");Draw();
            if(!app.Prices.Enabled){autoNote=Local("Activá precios para consultar pesos y ofertas.","Enable prices for weights and listings.");CraftDraw();return;}
            try
            {
                var fixedMod=it.Options.FirstOrDefault(x=>x.name==orb).mod;
                if(fixedMod!=null){craftTarget=fixedMod;autoOdds=100;}
                else
                {
                    var table=await LoadCraftWeights();
                    if(!Valid())return;
                    var chances=table.Chances(it,orb);
                    if(chances!=null)
                    {
                        if(selected==null)craftTarget=it.Legal(orb).Where(m=>m.TargetMin.HasValue && !string.IsNullOrEmpty(m.Hash) && chances.ContainsKey(m.Id))
                            .OrderByDescending(m=>CraftItem.Priority(m.Line,craftFocus)).ThenBy(m=>m.Tier)
                            .ThenByDescending(m=>m.Group=="IncreasedLife" || m.Line.Contains("Movement Speed")).ThenByDescending(m=>m.Level).FirstOrDefault();
                        if(craftTarget!=null && chances.TryGetValue(craftTarget.Id,out double pct))autoOdds=pct;
                    }
                }
                autoNote=autoOdds.HasValue?null:Local("Sin pesos compatibles para este objetivo.","No matching weights for this target.");
                CraftDraw();
                if(craftTarget==null)return;
                await app.Prices.Ensure(orb.Contains("Essence")?"Essences":"Currency");
                if(!Valid())return;
                double? now=null;
                var quote=await app.Prices.Lookup(craftText,Valid,app.History,v=>now=v);
                if(!Valid())return;
                automaticCurrent=now;craftQuote=quote;craftCurrent=now.HasValue?CF(now.Value):"";
                if(craftTarget.TargetMin.HasValue && !string.IsNullOrEmpty(craftTarget.Hash))TargetQuote();
                else CraftDraw();
            }
            catch(Exception){if(Valid()){autoNote=Local("Consulta incompleta. Revisá conexión y cobertura.","Incomplete lookup. Check coverage and connection.");CraftDraw();}}
        }
        async void TargetQuote()
        {
            var target=craftTarget;
            int version=++craftVersion;
            bool Valid()=>version==craftVersion && craftLeague==app.League;
            if(target==null || !app.Prices.Enabled)return;
            automaticSale=indicativeSale=null;craftTargetNote=Local("Buscando comparables…","Finding comparables…");CraftDraw();
            try
            {
                craftSuccess="";
                var mods=new List<object>();
                if(craftRarity!="Normal")
                {
                    var parsed=await app.Engine.Call("tradeFilters",new Dictionary<string,object>{{"text",craftText}});
                    if(!Valid())return;
                    if(parsed["unsupported"].Count>0 || parsed["mods"].Count(x=>x["kind"].Text=="explicit")<craftItem.Rolls.Count) throw new InvalidOperationException();
                    foreach(var m in parsed["mods"].Where(x=>x["kind"].Text=="explicit"))
                        mods.Add(new {kind="explicit",ids=m["ids"].Select(x=>x.Text).ToArray(),value=m["value"].Number,invert=m["invert"].True});
                }
                mods.Add(new {kind="explicit",ids=new[]{"explicit.stat_"+target.Hash},value=target.TargetMin,craftMinimum=true});
                var details=Json.Read(Json.Write(new {mods=mods.ToArray(),craftTarget=true,craftLevel=craftItem.Level}));
                string rarity=chosenOrb=="Orb of Transmutation" || chosenOrb=="Orb of Augmentation"?"Magic":"Rare";
                double? amount=null,rough=null;
                var quote=await MarketQuote.Check(craftLeague,craftBase,rarity,Valid,details,
                    coin=>coin=="divine"?CraftRate("Divine Orb"):coin=="chaos"?CraftRate("Chaos Orb"):null,v=>amount=v,v=>rough=v);
                if(!Valid())return;
                automaticSale=amount;indicativeSale=rough;craftTargetNote=quote;
                if(amount.HasValue)craftSuccess=CF(amount.Value);
            }
            catch(Exception){if(Valid())craftTargetNote=Local("No se pudo tasar el objetivo.","Target quote unavailable.");}
            CraftDraw();
        }
        void CraftScenario(CraftItem it)
        {
            CHead(Local("¿Conviene el próximo paso?","Is the next step worth it?"));
            if(autoNote!=null)CLine(autoNote,"Gold");
            if(autoOdds.HasValue && craftTarget!=null)
            {
                double p=autoOdds.Value;
                CLine((it.Options.Any(x=>x.name==chosenOrb)?Local("Afijo fijo","Fixed affix"):"Craft of Exile")+" · "+CF(p)+"%  ·  ≈ 1 / "+CF(100/p),"Gold",15);
                var costNow=CraftRate(chosenOrb);var currentNow=automaticCurrent;var saleNow=automaticSale;
                if(costNow.HasValue && currentNow.HasValue)
                {
                    double capital=currentNow.Value+costNow.Value;
                    CLine(Local("Venta mínima si acertás · ","Break-even sale on hit · ")+CraftUnit(capital*100/p));
                    if(saleNow.HasValue)
                    {
                        double delta=CraftDeal.Profit(saleNow.Value,0,p,capital);
                        CLine((delta>0?Local("Conviene según ofertas","Favorable at asking prices"):Local("No gastaría por este objetivo solo","Skip for this target alone"))+"   Δ "+CraftUnit(delta),delta>0?"Good":"Gold",15);
                    }
                    else if(indicativeSale.HasValue)
                    {
                        bool covers=indicativeSale.Value*p/100>capital;
                        CLine(covers?Local("Esperaría · precios demasiado dispersos.","Wait · prices too dispersed."):Local("No gastaría por este objetivo · la mediana no cubre el riesgo.","Skip this target · median does not cover risk."),"Gold");
                        CLine(Local("Mediana orientativa · ","Indicative median · ")+CraftUnit(indicativeSale.Value)+Local(" · baja confianza"," · low confidence"));
                    }
                    else CLine(Local("Falta una cotización fiable del resultado.","No reliable outcome quote yet."));
                }
                else CLine(Local("Sin precio fiable del objeto o del orbe.","Missing reliable item or orb price."));
                CLine(Local("Primer intento · un objetivo, sin reventa del fallo. Otros buenos resultados pueden mejorar el margen.","First attempt · one target, zero resale on miss. Other good rolls can improve the margin."));
            }
            if(!it.CanPlan || it.Next==null) CLine(Local("Solo cálculo manual. No se comprobó un paso válido.","Manual estimate only. No step verified."),"Bad");
            else
            {
                if(chosenOrb==null)chosenOrb=it.Next;
                CLine(chosenOrb+(craftTarget!=null?"  ·  "+craftTarget.Label:""),"Text",14);
                if(craftTarget==null)body.Children.Add(Ui.Button(Local("Elegir afijo en Objeto","Pick a target in Item"),()=>{craftPage=0;Draw();},true));
                if(craftTarget?.TargetMin!=null && !string.IsNullOrEmpty(craftTarget.Hash) && app.Prices.Enabled)
                {
                    body.Children.Add(Ui.Button(Local("Consultar objetos similares al objetivo","Price comparable outcomes"),TargetQuote,true));
                    CLine(Local("Usa ofertas por base y afijos aproximados. El tier puede variar.","Based on asking prices for similar rolls. Tier may differ."));
                    if(craftTargetNote!=null)CLine(craftTargetNote,"Gold");
                }
            }
            var price=CraftRate(chosenOrb);
            bool fixedAffix=craftTarget!=null && it.Options.Any(x=>x.name==chosenOrb && x.mod.Id==craftTarget.Id);
            string recipe=null;
            if(craftTarget!=null && it.CanPlan && !fixedAffix)
            {
                recipe=it.Recipe(chosenOrb,craftTarget);
                var sample=craftBook.FirstOrDefault(x=>x.League==craftLeague && x.Recipe==recipe);
                if(sample!=null && craftTrials=="" && craftHits==""){craftTrials=sample.Trials.ToString();craftHits=sample.Hits.ToString();}
                CLine(Local("Muestra acumulada para este paso. Incluí todos los fallos. Usá 0 y 0 para borrar.","Cumulative sample for this step. Include every miss. Enter 0 and 0 to clear."));
                CField(Local("Aciertos del tier o mejor","Hits at tier or better"),craftHits,v=>craftHits=v);
                CField(Local("Intentos totales","Total trials"),craftTrials,v=>craftTrials=v);
                body.Children.Add(Ui.Button(Local("Actualizar muestra","Update sample"),()=>{
                    if(!int.TryParse(craftTrials,out int n)||!int.TryParse(craftHits,out int k)||n<0||k<0||k>n){Status(Local("Revisá los conteos.","Check counts."));return;}
                    ChangeCraft(list=>{
                        list.RemoveAll(x=>x.Recipe==recipe && x.League==craftLeague);
                        if(n>0)list.Add(new CraftDeal{Recipe=recipe,League=craftLeague,Hits=k,Trials=n});
                    });
                    if(n==0){craftTrials=craftHits="";CraftDraw();}
                },true));
            }
            CLine(Local("Importes en exaltados. Usá precios netos de venta.","Values in exalts. Use net sale prices."));
            CField(Local("Vender ahora","Sell now"),craftCurrent,v=>craftCurrent=v);
            CField(Local("Costo del paso","Step cost"),craftCost!=""?craftCost:price.HasValue?CF(price.Value):"",v=>craftCost=v);
            CField(Local("Venta si sale bien","Sale on success"),craftSuccess,v=>craftSuccess=v);
            if(!fixedAffix)CField(Local("Venta si falla","Sale on failure"),craftFail,v=>craftFail=v);
            if(fixedAffix)CLine(Local("Esencia · afijo previsto 100%, sin garantizar el valor del roll ni la venta.","Essence · expected affix 100%, roll value and sale not guaranteed."));
            else CField(Local("Ajustar % (opcional)","Override % (optional)"),craftChance,v=>craftChance=v);
            CField(Local("Rebaja de reventa (%)","Resale discount (%)"),craftDiscount,v=>craftDiscount=v);
            CField(Local("Piezas independientes","Independent items"),craftRuns,v=>craftRuns=v);
            var result=Ui.Text("","Gold",13);result.TextWrapping=TextWrapping.Wrap;
            var actions=new WrapPanel();
            void Evaluate(bool save)
            {
                double? current=ParseCraft(craftCurrent),cost=craftCost==""?price:ParseCraft(craftCost),win=ParseCraft(craftSuccess),loss=ParseCraft(craftFail),chance=ParseCraft(craftChance);
                double? lower=null,upper=null;
                string source=Local("Hipótesis","Assumed");
                if(fixedAffix){chance=100;loss=0;source=Local("Afijo fijo","Fixed affix");}
                else if(chance==null && autoOdds.HasValue){chance=autoOdds;source="Craft of Exile";}
                else if(recipe!=null && chance==null && (craftTrials!="" || craftHits!=""))
                {
                    if(!int.TryParse(craftTrials,out int n)||!int.TryParse(craftHits,out int k)||n<=0||k<0||k>n){result.Text=Local("Revisá aciertos e intentos.","Check hits and trials.");return;}
                    chance=100.0*k/n;
                    var bounds=CraftDeal.Interval(k,n);lower=bounds.low;upper=bounds.high;
                    source=k+"/"+n;
                }
                var discount=ParseCraft(craftDiscount);
                if(!discount.HasValue || discount>100 || !int.TryParse(craftRuns,out int runs) || runs<1 || runs>100000){result.Text=Local("Rebaja 0–100%. Piezas 1–100000.","Discount 0–100%. Items 1–100000.");return;}
                if(current==null || cost==null || win==null || loss==null || win<=loss){result.Text=Local("Completá los precios y costos. El éxito debe valer más que el fallo.","Enter prices and costs. Success must be worth more than failure.");return;}
                win*=1-discount.Value/100;loss*=1-discount.Value/100;
                double capital=current.Value+cost.Value;
                double threshold=win==loss?(capital>0?101:0):(current.Value+cost.Value-loss.Value)*100/(win.Value-loss.Value);
                result.Text=threshold>100?Local("Ni el éxito cubre el gasto.","Even success would lose money."):Local("Punto de equilibrio · ","Break-even · ")+CF(Math.Max(0,threshold))+"%";
                if(chance==null || chance>100){result.Text+=Local("\nProbá una probabilidad de 0 a 100.","\nTest a probability from 0 to 100.");return;}
                double diff=CraftDeal.Profit(win.Value,loss.Value,chance.Value,current.Value+cost.Value);
                double Margin(double p)=>CraftDeal.Profit(win.Value,loss.Value,p,capital);
                double floor=Margin(lower??chance.Value);
                result.Text+="\n"+source+" · "+CF(chance.Value)+"%   Δ "+CraftUnit(diff)+(capital>0?"   ROI "+CF(100*diff/capital)+"%":"");
                if(lower.HasValue)result.Text+="\nWilson 95% · "+CF(lower.Value)+"–"+CF(upper.Value)+"%\nΔ "+CraftUnit(floor)+" … "+CraftUnit(Margin(upper.Value));
                result.Text+="\n"+(diff<=0?Local("Vender ahora","Sell now"):floor<=0?Local("Margen incierto","Uncertain margin"):Local("Margen positivo según el escenario","Positive scenario margin"));
                result.Text+="\n"+Local("Riesgo de pérdida por pieza ","Loss risk per item ")+CF(CraftDeal.Risk(win.Value,loss.Value,chance.Value,capital))+"%";
                if(!fixedAffix)result.Text+="   "+Local("Si falla ","On failure ")+CraftUnit(loss.Value-capital);
                if(runs>1)result.Text+="\n"+runs+" × · "+Local("Capital ","Capital ")+CraftUnit(capital*runs)+"   Δ "+CraftUnit(diff*runs)+"\n"+Local("Al menos un acierto ","At least one hit ")+CF(CraftDeal.AtLeastOne(chance.Value,runs))+"%";
                if(save) {craftPage=3; ChangeCraft(list=>list.Add(new CraftDeal{Date=DateTime.Now.ToString("yyyy-MM-dd HH:mm"),Id=Guid.NewGuid().ToString("N"),Item=craftName,Base=craftBase,League=craftLeague,
                    Step=runs+" × "+(chosenOrb??Local("Manual","Manual"))+" · "+source+" · "+CF(chance.Value)+"%"+(craftTarget==null?"":" · "+craftTarget.Line),Cost=capital*runs,Expected=diff*runs,FloorProfit=floor*runs}));}
            }
            actions.Children.Add(Ui.Primary(Local("Calcular","Calculate"),()=>Evaluate(false)));
            actions.Children.Add(Ui.Button(Local("Guardar escenario","Save scenario"),()=>Evaluate(true),true));
            body.Children.Add(actions);body.Children.Add(result);
            CLine(Local("Prioridad de cálculo · ajuste manual, Craft of Exile, muestra. El intervalo solo mide incertidumbre del acierto. Precios fijos por resultado. Δ frente a vender hoy.","Order · override, Craft of Exile, sample. Interval covers hit rate only. Fixed outcome prices. Δ vs selling now."));
        }
        string pendingSale,pendingAmount="";
        void CraftHistory()
        {
            bool plans=craftPage==3;
            var league=app.League;
            var records=craftBook.Where(x=>x.Recipe==null && x.League==league && x.Expected.HasValue==plans).ToArray();
            CHead(league+"  ·  "+(plans?Local("Escenarios guardados","Saved scenarios"):Local("Resultados reales","Actual results")));
            if(plans)
            {
                DiscoverCraft();
                CField(Local("Presupuesto total en ex","Total budget in ex"),craftBudget,v=>craftBudget=v);
                body.Children.Add(Ui.Button(Local("Ordenar por margen inferior","Rank by lower margin"),Draw,true));
                double cap=ParseCraft(craftBudget)??double.MaxValue;
                records=records.Where(x=>x.Cost<=cap).OrderByDescending(x=>x.FloorProfit??x.Expected).ToArray();
                CLine(Local("Escenarios propios. Incluyen el valor actual de la base. Revisá los precios antes de comprar.","Your scenarios include current item value. Recheck prices before buying."));
            }
            else
            {
                var sold=records.Where(x=>x.Sale.HasValue).Select(x=>x.Id).Distinct().ToArray();
                CLine(Local("Ganancia realizada · ","Realized profit · ")+CraftUnit(records.Where(x=>sold.Contains(x.Id)).Sum(x=>(x.Sale??0)-x.Cost))+"  ·  "+Local("Invertido sin vender ","Unsold cost ")+CraftUnit(records.Where(x=>!sold.Contains(x.Id)).Sum(x=>x.Cost)),"Gold");
                if(craftLeague==league && craftText!=null)
                {
                    var open=records.Where(x=>x.Base==craftBase && !sold.Contains(x.Id)).GroupBy(x=>x.Id).ToList();
                    if(!open.Any(g=>g.Key==craftId))craftId=null;
                    string fresh=Local("Nueva pieza","New item");
                    var names=new[]{fresh}.Concat(open.Select(g=>g.First().Item+" · "+g.First().Date+" · "+CraftUnit(g.Sum(x=>x.Cost)))).ToArray();
                    body.Children.Add(Ui.Menu(names[open.FindIndex(g=>g.Key==craftId)+1],names,i=>{craftId=i==0?null:open[i-1].Key;Draw();}));
                    string step=craftId==null?Local("Base","Base"):previousCraftAction??Local("Gasto manual","Manual cost");
                    CLine(craftName+" · "+step,"Text");
                    CField(Local("Costo confirmado en ex","Confirmed cost in ex"),craftSpend,x=>craftSpend=x);
                    void Record(bool sale)
                    {
                        var value=ParseCraft(sale?craftSale:craftSpend);
                        if(!value.HasValue || (sale && craftId==null)){Status(Local("Revisá el importe.","Check amount."));return;}
                        string id=craftId??Guid.NewGuid().ToString("N");
                        var row=new CraftDeal{League=league,Id=id,Base=craftBase,Item=craftName,Date=DateTime.Now.ToString("yyyy-MM-dd HH:mm"),Step=sale?Local("Venta","Sale"):step,Cost=sale?0:value.Value,Sale=sale?value:null};
                        craftId=sale?null:id;craftSale=craftSpend="";ChangeCraft(list=>list.Add(row));
                    }
                    body.Children.Add(Ui.Button(Local("Anotar costo","Record cost"),()=>Record(false),true));
                    if(craftId!=null)
                    {
                        CField(Local("Precio cobrado en ex","Actual sale in ex"),craftSale,x=>craftSale=x);
                        body.Children.Add(Ui.Button(Local("Confirmar venta","Confirm sale"),()=>Record(true),true));
                    }
                }
                var invested=records.Where(x=>sold.Contains(x.Id)).Sum(x=>x.Cost);
                var earned=records.Sum(x=>x.Sale??0);
                if(sold.Length>0)CLine(Local("Vendidas ","Sold ")+sold.Length+" · "+Local("Cobrado ","Revenue ")+CraftUnit(earned)+(invested>0?" · ROI "+CF(100*(earned-invested)/invested)+"%":""));
                var others=records.Where(x=>!sold.Contains(x.Id) && (craftLeague!=league || craftText==null || craftBase!=x.Base)).GroupBy(x=>x.Id).ToList();
                if(others.Count>0)
                {
                    CHead(Local("Otras piezas pendientes","Other unsold items"));
                    var names=new[]{Local("Seleccionar venta","Select sale")}.Concat(others.Select(g=>g.First().Item+" · "+g.First().Date+" · "+CraftUnit(g.Sum(x=>x.Cost)))).ToArray();
                    int index=others.FindIndex(g=>g.Key==pendingSale);
                    body.Children.Add(Ui.Menu(names[index+1],names,i=>{pendingSale=i==0?null:others[i-1].Key;pendingAmount="";Draw();}));
                    if(index>=0)
                    {
                        var piece=others[index].First();
                        CField(Local("Cobrado en ex","Received in ex"),pendingAmount,v=>pendingAmount=v);
                        body.Children.Add(Ui.Button(Local("Registrar esta venta","Record this sale"),()=>{
                            var amount=ParseCraft(pendingAmount);
                            if(!amount.HasValue || league!=app.League || craftBook.Any(x=>x.Id==piece.Id && x.Sale.HasValue)){Status(Local("Revisá la venta.","Check sale."));return;}
                            pendingSale=null;pendingAmount="";
                            ChangeCraft(list=>list.Add(new CraftDeal{League=league,Id=piece.Id,Base=piece.Base,Item=piece.Item,Date=DateTime.Now.ToString("yyyy-MM-dd HH:mm"),Step=Local("Venta","Sale"),Sale=amount}));
                        },true));
                    }
                }
                records=records.Reverse().ToArray();
            }
            if(records.Length==0)CLine(plans?Local("Guardá una simulación para comparar alternativas.","Save a simulation to compare outcomes."):Local("Todavía no hay movimientos.","No transactions yet."));
            foreach(var x in records.Take(50))
            {
                body.Children.Add(Ui.Rule(5));
                CLine(x.Item+" · "+x.Step,"Text");
                CLine(x.Date+"  ·  "+(plans?Local("Capital ","Capital ")+CraftUnit(x.Cost)+"   Δ "+CraftUnit(x.Expected.Value):CraftUnit(x.Sale??x.Cost)),"Gold");
                if(plans && x.FloorProfit<x.Expected)CLine(Local("Margen inferior ","Lower margin ")+CraftUnit(x.FloorProfit.Value));
                if(plans)body.Children.Add(Ui.Button(Local("Buscar base","Find base"),()=>{try{Trade.Open(Trade.NormalBase(x.Base),league);}catch(Exception e){Status(e.Message);}},true));
                if(plans || x==records[0])body.Children.Add(Ui.Button(plans?Local("Quitar","Remove"):Local("Deshacer último","Undo latest"),()=>ChangeCraft(list=>list.Remove(x)),true));
            }
        }
    }
}
