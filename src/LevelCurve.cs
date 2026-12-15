using System;
using System.Collections.Generic;
using System.Linq;

namespace PobOverlay
{
    // Cumulative experience at levels 1..100, from the game's ExperienceLevels table.
    static class LevelCurve
    {
        internal static readonly long[] Start={0,0,525,1760,3781,7184,12186,19324,29377,43181,61693,85990,117506,157384,207736,269997,346462,439268,551295,685171,843709,1030734,1249629,1504995,1800847,2142652,2535122,2984677,3496798,4080655,4742836,5490247,6334393,7283446,8348398,9541110,10874351,12361842,14018289,15859432,17905634,20171471,22679999,25456123,28517857,31897771,35621447,39721017,44225461,49176560,54607467,60565335,67094245,74247659,82075627,90631041,99984974,110197515,121340161,133497202,146749362,161191120,176922628,194049893,212684946,232956711,255001620,278952403,304972236,333233648,363906163,397194041,433312945,472476370,514937180,560961898,610815862,664824416,723298169,786612664,855129128,929261318,1009443795,1096169525,1189918242,1291270350,1400795257,1519130326,1646943474,1784977296,1934009687,2094900291,2268549086,2455921256,2658074992,2876116901,3111280300,3364828162,3638186694,3932818530,4250334444};
        public static int Level(double xp)
        {
            if(xp<0 || xp>Start[100]) return 0;
            int i=1;
            while(i<100 && xp>=Start[i+1]) i++;
            return i;
        }
        public static double Fraction(int level,double xp) => level==100 ? 1 :
            level<1 || level>100 ? 0 : Math.Max(0,Math.Min(1,(xp-Start[level])/(Start[level+1]-Start[level])));
        public static string Eta(double xp,double? hourly)
        {
            int level=Level(xp);
            if(level==100) return "MAX";
            if(level==0 || !(hourly>0)) return "–";
            double minutes=Math.Ceiling((Start[level+1]-xp)*60/hourly.Value);
            if(minutes>5999) return "> 99 h";
            return (minutes>=60 ? (int)minutes/60+" h ":"")+((int)minutes%60)+" min";
        }
    }

    static class BarRead
    {
        // A valid HUD has regularly spaced dark dividers and a continuous warm fill.
        internal static double? Fraction(double[] light,double[] warmth,double[] marks)
        {
            int width=light.Length;
            if(width<480 || marks.Length!=width || warmth.Length!=width) return null;
            int ticks=0, radius=Math.Max(1,width/650);
            for(int n=1;n<20;n++)
            {
                int x=(int)Math.Round(width*(.5+(n-10)*.0503));
                double low=255;
                for(int j=x-radius;j<=x+radius;j++) low=Math.Min(low,marks[j]);
                double sides=(marks[x-4*radius]+marks[x+4*radius])/2;
                if(sides-low>=6 && low<sides*.78) ticks++;
            }
            if(ticks<16) return null;
            var chunks=new List<(int x,double l,double w)>();
            int step=Math.Max(2,width/320);
            for(int x=step;x<width-step;x+=step)
            {
                double phase=(x/(double)width-.5)/.0503;
                if(Math.Abs(phase-Math.Round(phase))<.09) continue;
                double l=0,w=0;
                for(int j=0;j<step;j++) {l+=light[x+j];w+=warmth[x+j];}
                chunks.Add((x,l/step,w/step));
            }
            int edge=0,count=chunks.Count;
            var first=chunks.Take(4).Average(p=>p.l);
            var last=chunks.Skip(count-4).Average(p=>p.l);
            if(first<last*1.85 || first<25 || last<2) return null;
            double cut=(first+last)/2;
            int bad=chunks.Count(p=>p.l>=cut),best=bad;
            for(int i=0;i<count;i++)
            {
                bad+=(chunks[i].l>=cut && chunks[i].w>.13) ? -1 : 1;
                if(bad<best){best=bad;edge=i+1;}
            }
            return best<=count*.035 && edge>1 && edge<count-1 ? (double?)chunks[edge].x/width : null;
        }
    }
    sealed class LiveProgress
    {
        double? candidate;
        public double? Value {get;private set;}
        public DateTime Seen {get;private set;}
        public void Clear(){candidate=Value=null;Seen=default;}
        public bool Accept(double? sample,double imported,DateTime time)
        {
            int lv=LevelCurve.Level(imported);
            if(!sample.HasValue || lv<1 || lv>=100 || sample<0 || sample>1){candidate=null;return false;}
            double old=LevelCurve.Fraction(lv,Value??imported);
            if(sample.Value<old-.12 || sample.Value>old+.27){candidate=null;return false;}
            double? prev=candidate;candidate=sample;
            if(!prev.HasValue || Math.Abs(sample.Value-prev.Value)>.025) return false;
            var xp=LevelCurve.Start[lv]+sample.Value*(LevelCurve.Start[lv+1]-LevelCurve.Start[lv]);
            if(!Value.HasValue || Math.Abs(sample.Value-old)>.004) Value=Math.Round(xp);
            Seen=time;return true;
        }
    }
}
