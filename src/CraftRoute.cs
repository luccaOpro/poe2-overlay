using System;
using System.Collections.Generic;
using System.Linq;

namespace PobOverlay
{
    sealed class CraftBand
    {
        public CraftMod Mod;
        public double Low,High,Percent;
        public int Priority;
    }
    sealed class CraftBatch
    {
        public CraftBand[] Bands;
        public double? Price;
        public bool Checked;
        public SaleSignal Sale;
        public double Percent=>Bands.Sum(x=>x.Percent);
    }
    sealed class CraftRoute
    {
        public string Orb,Rarity;
        public double? Cost,Reference;
        public bool ReferenceChecked;
        public double? Estimate(double? current)=>Reference.HasValue ? Revenue+Math.Max(0,100-Coverage)*Reference.Value/100-current-Cost : Margin(current);
        public readonly List<CraftBatch> Batches=new List<CraftBatch>();
        public double Coverage=>Batches.Where(x=>x.Price.HasValue).Sum(x=>x.Percent);
        public double Revenue=>Batches.Where(x=>x.Price.HasValue).Sum(x=>x.Price.Value*x.Percent/100);
        public double? LiquidMargin(double current)
        {
            var usable=Batches.Where(b=>b.Price.HasValue && b.Sale?.TryList==true).ToArray();
            if(usable.Length==0 || !Cost.HasValue)return null;
            return usable.Sum(b=>b.Sale.Typical*b.Percent/100)-Cost.Value-current;
        }
        public double? Margin(double? current)=>Coverage>0?Revenue-current-Cost:null;
        public double ProfitChance(double current)=>Batches.Where(x=>x.Price>current+Cost).Sum(x=>x.Percent);
        public static CraftRoute Create(CraftItem item,string orb,Dictionary<string,double> exact,int focus)
        {
            var route=new CraftRoute{Orb=orb,Rarity=orb=="Orb of Transmutation" || orb=="Orb of Augmentation"?"Magic":"Rare"};
            var fixedMod=item.Options.FirstOrDefault(o=>o.name==orb).mod;
            if(fixedMod!=null)exact=new Dictionary<string,double>{{fixedMod.Id,100}};
            if(exact==null || exact.Values.Sum()>100.000001 || exact.Values.Any(v=>v<=0))return route;
            var bands=new List<CraftBand>();
            var choices=fixedMod!=null?new[]{fixedMod}:item.Legal(orb);
            foreach(var g in choices.Where(m=>exact.ContainsKey(m.Id) && m.TargetMin.HasValue && !string.IsNullOrEmpty(m.Hash))
                .GroupBy(m=>(m.Hash,top:m.Tier<=2)))
            {
                CraftBand band=null;
                foreach(var m in g.OrderBy(m=>m.TargetMin))
                {
                    if(band==null || m.TargetMin>band.High+1 || m.TargetMin<=band.High)
                    {
                        band=new CraftBand{Mod=m,Low=m.TargetMin.Value,Priority=CraftItem.Priority(m.Line,focus)+(g.Key.top?6:0)};
                        bands.Add(band);
                    }
                    band.High=m.MaxRoll.Value;
                    band.Percent+=exact[m.Id];
                }
            }
            // A range appears in exactly one price basket. Never add cumulative tier chances.
            foreach(var group in bands.OrderByDescending(x=>x.Priority).ThenByDescending(x=>x.Percent).GroupBy(x=>x.Priority>=6))
            {
                var pending=group.ToList();
                while(pending.Count>0)
                {
                    var batch=pending.GroupBy(x=>x.Mod.Hash).Select(x=>x.First()).Take(8).ToArray();
                    route.Batches.Add(new CraftBatch{Bands=batch});
                    foreach(var b in batch)pending.Remove(b);
                }
            }
            return route;
        }
    }
}
