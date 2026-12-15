using System;
using System.Linq;
using System.Windows.Controls;
using System.Text.RegularExpressions;

namespace PobOverlay
{
    partial class PanelWindow
    {
        bool prepOpen,splitGap;
        int prepElement=-1;
        void MapPrep()
        {
            body.Children.Add(ProfileBar(Local("Preparación para mapas","Map readiness"),prepOpen,()=>{prepOpen=!prepOpen;Draw();}));
            if(!prepOpen) return;
            var s=app.State;
            var sum=s["summary"];
            var box=new StackPanel();
            body.Children.Add(box);
            void Line(string text,string color="Soft")=>box.Children.Add(Ui.Text(text,color,13));
            Line(Local("Vida ","Life ")+N(sum["life"].Number)+"    ·    "+Local("Escudo ","ES ")+N(sum["es"].Number)+"    ·    "+Local("Maná ","Mana ")+N(sum["mana"].Number),"Text");
            if(app.Settings.MapAlerts && app.StoneOwner==app.RuleKey && app.LastStone!=null)
            {
                box.Children.Add(Ui.Rule(6));
                Line(Local("Última piedra copiada","Last copied waystone"),"Gold");
                foreach(var line in MapRules.Review(app.LastStone,app.Rules(),Lang.English,s).Split('\n'))
                    Line(Regex.Replace(line,@"\^(?:x[\da-fA-F]{6}|7)",""),line.StartsWith("^xFF")?"Bad":"Text");
            }
            else Line(Local("Copiá una piedra con Ctrl+C para revisar sus riesgos.","Copy a waystone with Ctrl+C to check its risks."));
            box.Children.Add(Ui.Rule(6));
            Line(Local("Resistencias estimadas en mapas","Estimated map resistances"),"Gold");
            double Gap(int i)=>(s["resistCaps"][resists[i]].Number??75)-(MapRules.Project(s,resists[i])??double.NaN);
            foreach(int i in Enumerable.Range(0,4).OrderByDescending(Gap))
            {
                var key=resists[i];
                double gap=Gap(i);
                string label=Local(resistNames[i],resistKeys[i])+"   "+N(MapRules.Project(s,key))+" / "+N(s["resistCaps"][key].Number??75)+"%";
                if(!(gap>0)){Line(label,double.IsNaN(gap)?"Soft":"Good");continue;}
                box.Children.Add(Ui.Row(Ui.Text(label,"Text",13),Ui.Chip(Local("Cubrir +","Cover +")+Math.Ceiling(gap)+"%",prepElement==i,()=>{prepElement=prepElement==i?-1:i;Draw();})));
                if(prepElement!=i) continue;
                var split=new WrapPanel();
                split.Children.Add(Ui.Chip(Local("Una pieza","One item"),!splitGap,()=>{splitGap=false;Draw();}));
                split.Children.Add(Ui.Chip(Local("Mitad por pieza","Half per item"),splitGap,()=>{splitGap=true;Draw();}));
                box.Children.Add(split);
                if(splitGap) Line(Local("Buscá cada pieza por separado y simulá ambas en Comparados.","Search each slot separately and test both in Compared."),"Gold");
                Line(Local("Elegí qué reemplazar. El mínimo incluye los bonos directos detectados. Confirmá el cambio con Ctrl+C.","Pick a slot. Minimum includes detected direct bonuses. Check the swap with Ctrl+C."));
                var slots=new WrapPanel();
                foreach(var entry in new[]{"Ring 1","Ring 2","Belt","Boots","Helmet","Gloves","Body Armour","Amulet"}
                    .Select(slot=>new {slot,item=s["items"].FirstOrDefault(x=>x["slot"].Text==slot)})
                    .OrderBy(x=>MapRules.Contribution(x.item,key)))
                {
                    int min=(int)Math.Ceiling(gap/(splitGap?2:1))+MapRules.Contribution(entry.item,key);
                    var button=Ui.Chip(Names.Slot(entry.slot)+" +"+min+"%",false,()=>{
                        OpenTradeSlot(entry.slot);
                        if(!trade.RequireMinimum("pseudo.pseudo_total_"+key+"_resistance","+#% total "+resistKeys[i]+" Resistance",min,true))
                            Status(Local("Revisá los filtros de Tienda.","Check market filters."));
                        Draw();
                    });
                    button.ToolTip=entry.item?["name"].Text??Names.Slot(entry.slot);
                    slots.Children.Add(button);
                }
                box.Children.Add(slots);
            }
            box.Children.Add(Ui.Rule(6));
        }
    }
}
