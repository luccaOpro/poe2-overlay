using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    partial class PanelWindow
    {
        string craftText,craftBase,craftName,craftRarity,craftQuote,craftLeague,craftError,craftDiff,craftId;
        string craftCurrent="",craftSuccess="",craftFail="",craftChance="",craftCost="",craftSpend="",craftSale="",craftBudget="",craftSearch="";
        string craftHits="",craftTrials="",craftRuns="1",craftDiscount="0";
        string chosenOrb,craftTargetNote,previousCraftAction;
        int craftFocus,craftPage,craftVersion;
        bool craftLoading,craftMore,craftStoreFailed;
        CraftData craftData;
        CraftItem craftItem,craftBefore;
        CraftMod beforeTarget;
        string beforeOrb;
        CraftMod craftTarget;
        List<CraftDeal> craftBook;
        static string CraftPath=>Path.Combine(Settings.Folder,"crafting-v1.json");
        static string CF(double x)=>x.ToString("0.####",CultureInfo.InvariantCulture);
        static double? ParseCraft(string x)=>double.TryParse((x??"").Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double n) && n>=0 && n<1e9 ? n : (double?)null;
        void CraftDraw(){if(tab=="Crafting") Redraw();}
        internal void CraftCopy(string text,ItemText item,string price)
        {
            if(item.Rarity!="Magic" && item.Rarity!="Rare" && item.Rarity!="Normal" && item.Rarity!="Unique") return;
            var basis=(item.Rarity=="Magic"?Icons.TradeBase(text,item.Rarity):null)??text.Replace("\r","").Split('\n').Skip(2).TakeWhile(x=>!x.StartsWith("---")).Take(2).LastOrDefault();
            if(string.IsNullOrEmpty(basis)) return;
            if(craftText!=text || craftLeague!=app.League)
            {
                ResetRoutes();if(craftPage==1)craftPage=0;
                bool same=craftBase==basis && craftLeague==app.League;
                craftDiff=null;
                if(same && craftText!=null)
                {
                    var lines=text.Replace("\r","").Split('\n').Except(craftText.Replace("\r","").Split('\n'))
                        .Where(x=>!x.StartsWith("{") && !x.Contains(":") && x!=item.Name && Regex.IsMatch(x,@"\d")).Take(2);
                    craftDiff=string.Join(" · ",lines);
                }
                craftBefore=same && craftTarget!=null && craftItem!=null && !craftItem.Options.Any(o=>o.name==chosenOrb)?craftItem:null;
                beforeTarget=craftTarget;beforeOrb=chosenOrb;
                previousCraftAction=same?chosenOrb:null;
                craftId=null;craftSpend=craftSale="";
                craftItem=null;craftTarget=null;chosenOrb=null;craftMore=false;
                craftCurrent=craftSuccess=craftFail=craftChance=craftCost=craftSearch="";
                craftHits=craftTrials="";autoNote=null;autoOdds=null;craftTargetNote=null;craftVersion++;
            }
            craftLeague=app.League;craftName=item.Name;craftRarity=item.Rarity;craftText=text;craftBase=basis;craftQuote=price;
            CraftDraw();
        }
        internal void CraftValue(string text,double value){if(text==craftText && craftLeague==app.League && craftCurrent=="")craftCurrent=CF(value);}
        internal void CraftQuote(string text,string price){if(text==craftText && craftLeague==app.League){craftQuote=price;CraftDraw();}}
        async void LoadCraft()
        {
            if(craftLoading) return;
            craftLoading=true;
            try
            {
                string pob=app.Settings.FindPob();
                if(pob==null) throw new FileNotFoundException();
                craftData=await Task.Run(()=>new CraftData(pob));
            }
            catch(Exception e){craftError=Local("No pude leer los datos de PoB.","Could not read PoB data.");Log.Write("craft: "+e.Message);}
            finally{craftLoading=false;}
            await Task.Yield(); CraftDraw();
        }
        void ReadCraftBook()
        {
            if(craftBook!=null)return;
            try{craftBook=File.Exists(CraftPath)?Json.Read<List<CraftDeal>>(File.ReadAllText(CraftPath)):new List<CraftDeal>();
                if(craftBook==null || craftBook.Any(x=>x==null)) throw new InvalidDataException();}
            catch(Exception){craftStoreFailed=true;craftBook=new List<CraftDeal>();}
        }
        void ChangeCraft(Action<List<CraftDeal>> action)
        {
            if(craftStoreFailed)return;
            var next=craftBook.ToList();action(next);
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                var temp=CraftPath+".tmp";
                File.WriteAllText(temp,Json.Write(next));
                if(File.Exists(CraftPath)) File.Replace(temp,CraftPath,null);else File.Move(temp,CraftPath);
                craftBook=next;
            }
            catch(Exception){craftStoreFailed=true;}
            CraftDraw();
        }
        void CLine(string s,string color="Soft",double size=13)
        {
            var t=Ui.Text(s,color,size);t.TextWrapping=TextWrapping.Wrap;t.Margin=new Thickness(3,3,3,3);body.Children.Add(t);
        }
        void CHead(string s){body.Children.Add(Ui.Rule(7));body.Children.Add(Ui.Title(s,"Gold"));}
        void CField(string label,string value,Action<string> set)
        {
            var b=Ui.Box(value,100);b.TextChanged+=(s,e)=>set(b.Text);
            body.Children.Add(Ui.Row(Ui.Text(label,"Text",13),b));
        }
        double? CraftRate(string name)
        {
            if(name=="Exalted Orb")return 1;
            if(string.IsNullOrEmpty(name))return null;
            var types=new[]{name.Contains("Essence")?"Essences":"Currency"};
            var at=app.Prices.OldestAt(types,out var offline);
            if(offline || at==null || DateTime.Now-at.Value>TimeSpan.FromHours(1))return null;
            return app.Prices.Peek(name,types)?.Ex;
        }
        async void RefreshCraft()
        {
            var version=craftVersion;
            try
            {
                await app.Prices.Ensure(new[]{"Currency","Essences"},true);
                if(version!=craftVersion || craftLeague!=app.League)return;
                double? now=null;
                var quote=await app.Prices.Lookup(craftText,()=>version==craftVersion && craftLeague==app.League,app.History,v=>now=v);
                if(version!=craftVersion || craftLeague!=app.League)return;
                automaticCurrent=now;craftQuote=quote;craftCurrent=now.HasValue?CF(now.Value):"";craftCost="";
            }
            catch(Exception){if(version==craftVersion)craftQuote=Local("Sin conexión","Offline");}
            CraftDraw();
        }
        void DrawCraft()
        {
            ReadCraftBook();
            var pages=new WrapPanel();
            var labels=new[]{Local("Objeto","Item"),Local("Simular","Simulate"),Local("Registro","Ledger"),Local("Oportunidades","Opportunities")};
            for(int i=0;i<labels.Length;i++){int n=i;pages.Children.Add(Ui.Chip(labels[n],craftPage==n,()=>{craftPage=n;scroll.ScrollToTop();Draw();}));}
            body.Children.Add(pages);
            if(craftStoreFailed)CLine(Local("Registro inaccesible. Guardado bloqueado para protegerlo.","Ledger unavailable. Writes disabled to protect it."),"Bad");
            if(craftPage>=2){CraftHistory();return;}
            if(craftText==null || craftLeague!=app.League)
            {
                CHead(Local("Copiá una pieza de equipo","Copy a piece of gear"));
                CLine(Local("En el juego, usá Ctrl+C. Volvé a copiar después de cada orbe.","In game, use Ctrl+C. Copy again after each orb."),"Text");
                CLine(app.League+"  ·  "+Local("El análisis usa los datos locales de PoB.","Analysis uses local PoB data."));
                return;
            }
            if(craftData==null)
            {
                if(craftError!=null){CLine(craftError,"Bad");body.Children.Add(Ui.Button(Local("Reintentar","Retry"),()=>{craftError=null;Draw();}));}
                else {CLine(Local("Leyendo afijos de PoB…","Reading PoB affixes…"));LoadCraft();}
                return;
            }
            if(craftItem==null)
            {
                if(craftRarity=="Magic" && !craftData.Bases.ContainsKey(craftBase))
                    craftBase=craftData.Bases.Keys.Where(x=>(" "+craftName+" ").IndexOf(" "+x+" ",StringComparison.OrdinalIgnoreCase)>=0).OrderByDescending(x=>x.Length).FirstOrDefault()??craftBase;
                craftItem=craftData.Inspect(craftText,craftBase,craftRarity);
            }
            var it=craftItem;
            var name=Ui.Text(craftName,Ui.Rarity(craftRarity.ToUpperInvariant()),16);
            var title=Ui.Beside(Icons.Item(craftName,craftBase,craftRarity,36),name,8);
            body.Children.Add(Ui.Row(title,Ui.Icon("\uE72C",Local("Actualizar precios","Refresh prices"),RefreshCraft)));
            CLine(craftBase+"   ·   ilvl "+(it.Level>0?it.Level.ToString():"?")+"   ·   "+craftLeague);
            if(craftQuote!=null && (craftQuote=="Consultando precio…" || craftQuote=="Checking price…") && !app.Importing)
                CLine(Local("Usá ↻ si cerraste la ficha antes de recibir el precio.","Use ↻ if you closed the tooltip before pricing finished."));
            if(!string.IsNullOrEmpty(craftQuote))CLine(craftQuote,"Gold");
            if(!string.IsNullOrEmpty(craftDiff))CLine(Local("Cambio en la misma base · ","Same base change · ")+craftDiff,"Good");
            var added=craftBefore?.Addition(it,beforeOrb);
            if(added!=null)
            {
                bool hit=craftBefore.Meets(added,beforeTarget);
                string key=craftBefore.Recipe(beforeOrb,beforeTarget);
                CLine(beforeOrb+" · "+beforeTarget.Label+" → "+added.Label,hit?"Good":"Gold");
                var confirm=new WrapPanel();
                confirm.Children.Add(Ui.Button(hit?Local("Anotar acierto","Record hit"):Local("Anotar fallo","Record miss"),()=>{
                    if(craftBefore==null || craftItem!=it || craftLeague!=app.League)return;
                    craftBefore=null;
                    ChangeCraft(list=>{
                        var old=list.FirstOrDefault(x=>x.League==craftLeague && x.Recipe==key);
                        if(old?.Trials==int.MaxValue)return;
                        if(old!=null)list.Remove(old);
                        list.Add(new CraftDeal{League=craftLeague,Recipe=key,Trials=(old?.Trials??0)+1,Hits=(old?.Hits??0)+(hit?1:0)});
                    });
                },true));
                confirm.Children.Add(Ui.Button(Local("Otra pieza","Different item"),()=>{craftBefore=null;Draw();},true));
                body.Children.Add(confirm);
            }
            if(it.Locked || !it.Standard || !it.Known)
                CLine(it.Locked?Local("Estado especial. No aplicar orbes sin revisar.","Special state. Review before crafting."):
                    !it.Standard?Local("Solo inspección. Base o reglas especiales.","Inspection only. Special base or rules."):
                    Local("Lectura incompleta. Usá Ctrl+Alt+C con el cliente en inglés. No se asumen huecos libres.","Incomplete read. Use Ctrl+Alt+C in the English client. No free slots assumed."),"Bad");
            if(craftPage==1){CraftScenario(it);return;}
            if(it.Inferred && it.CanPlan)CLine(Local("Afijos inferidos con Ctrl+C","Affixes inferred from Ctrl+C"));
            if(it.CanPlan && it.Next!=null)DrawRoutes(it);
            var types=new[]{Local("General","General"),Local("Esbirros","Minions"),Local("Ataque","Attack"),Local("Defensas","Defence")};
            body.Children.Add(Ui.Row(Ui.Text(Local("Prioridad de afijos","Affix focus")),Ui.Menu(types[craftFocus],types,i=>{craftFocus=i;ResetRoutes();Draw();})));
            foreach(bool prefix in new[]{true,false})
            {
                var rolls=it.Rolls.Where(x=>x.pre==prefix).ToArray();
                if(it.Rarity=="Normal" && rolls.Length==0)continue;
                CHead((prefix?Local("Prefijos","Prefixes"):Local("Sufijos","Suffixes"))+(it.Known&&it.Standard&&it.Limit>0?"   "+rolls.Length+"/"+it.Limit:""));
                foreach(var roll in rolls)
                {
                    int priority=CraftItem.Priority(roll.line,craftFocus);
                    CLine((roll.mod==null?"?":"T"+roll.mod.Tier)+"    "+roll.line,roll.mod==null?"Soft":priority>=3 && roll.mod.Tier<=2?"Good":"Text");
                }
                if(rolls.Length==0 && !it.Known)CLine(Local("Sin afijos identificados","No identified affixes"));
            }
            if(it.CanPlan)
            {
                var premium=it.Rolls.Count(r=>r.mod.Tier<=2 && CraftItem.Priority(r.line,craftFocus)>=3);
                if(it.Rolls.Count>0)CLine(premium>0?Local("Conservá los afijos verdes. Compará la venta antes de arriesgarlos.","Keep green affixes. Check sale value before risking them."):
                  Local("Sin afijos prioritarios T1–T2. Revisá el valor antes de gastar.","No priority T1–T2 affixes. Check value before spending."),premium>0?"Good":"Gold");
                CHead(Local("Próximo paso","Next step"));
                var actions=new List<string>();
                if(it.Next!=null)actions.Add(it.Next);
                if(it.Rarity=="Magic" && it.Next!="Regal Orb")actions.Add("Regal Orb");
                actions.AddRange(it.Options.OrderByDescending(x=>CraftItem.Priority(x.mod.Line,craftFocus)).Select(x=>x.name).Distinct());
                if(actions.Count==0)CLine(Local("Sin huecos. Tasá antes de modificar.","Full item. Price it before modifying."),"Gold");
                else
                {
                    if(!actions.Contains(chosenOrb))chosenOrb=actions[0];
                    body.Children.Add(Ui.Beside(OrbArt(chosenOrb,30),Ui.Menu(chosenOrb,actions.ToArray(),i=>{
                        chosenOrb=actions[i];craftCost=craftSuccess=craftFail=craftChance="";craftHits=craftTrials="";autoNote=null;autoOdds=null;craftTargetNote=null;craftTarget=null;craftVersion++;Draw();})));
                    var fixedMod=it.Options.FirstOrDefault(o=>o.name==chosenOrb).mod;
                    if(fixedMod!=null){craftTarget=fixedMod;CLine(Local("Esencia · ","Essence · ")+fixedMod.Line,"Good");}
                    var cost=CraftRate(chosenOrb);
                    CLine((cost.HasValue?CF(cost.Value)+" ex":Local("Costo sin confirmar","Unconfirmed cost"))+"  ·  "+(fixedMod!=null?Local("Mágico a raro","Magic to rare"):Local("Resultado aleatorio","Random result")));
                    body.Children.Add(Ui.Primary(Local("Evaluar antes de gastar","Evaluate before spending"),()=>AutoCraft(fixedMod)));
                }
                if(it.Next!=null && !it.Options.Any(x=>x.name==chosenOrb)) CraftPool(it);
            }
            CLine(Local("Tiers estimados por grupo y nivel. Verde indica prioridad del perfil, no precio de venta.","Tiers estimated by group and level. Green indicates profile priority, not sale value."));
        }
        void CraftPool(CraftItem it)
        {
            CHead(Local("Afijos objetivo","Target affixes"));
            var box=Ui.Box(craftSearch,160);
            box.TextChanged+=(s,e)=>craftSearch=box.Text;
            body.Children.Add(Ui.Row(box,Ui.Button(Local("Filtrar","Filter"),()=>{craftMore=false;Draw();},true)));
            var mods=it.Legal(chosenOrb)
                .Where(m=>m.Line.IndexOf(craftSearch.Trim(),StringComparison.OrdinalIgnoreCase)>=0)
                .OrderByDescending(m=>CraftItem.Priority(m.Line,craftFocus)).ThenBy(m=>m.Tier).ThenByDescending(m=>m.Level).ToList();
            var choices=craftMore?mods:mods.GroupBy(m=>m.Group).Select(g=>g.First()).Take(6);
            foreach(var mod in choices)
            {
                var b=Ui.Button((mod.Side=="Prefix"?"P  ":"S  ")+mod.Label,()=>AutoCraft(mod),true);
                b.ToolTip=mod.Name+" · ilvl "+mod.Level;body.Children.Add(b);
            }
            body.Children.Add(Ui.Button((craftMore?Local("Resumir","Collapse"):Local("Todos los tiers","All tiers"))+" · "+mods.Count,()=>{craftMore=!craftMore;Draw();},true));
        }
    }
}
