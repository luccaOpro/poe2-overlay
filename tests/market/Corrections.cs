using System;
using System.IO;
using System.Linq;

namespace PobOverlay
{
    static partial class Tests
    {
        static void TestCorrections()
        {
            object Ring(int n, int to) {
                var ok = new { from=75, to=75, toCap=75 };
                return new { slot="Ring "+n, score=15-3*n, resists=new { cold=ok, lightning=ok, chaos=ok, fire=new { from=75, to, toCap=75 } } };
            }
            var rings=Json.Read(Json.Write(new { results=new[]{ Ring(1,65), Ring(2,75) } }));
            Ok(Shopping.OrderComparison(rings,true).First()["slot"].Text=="Ring 2", "Ctrl+C respeta la posición segura aunque sume menos");
            Ok(Shopping.OrderComparison(rings,false).First()["slot"].Text=="Ring 1", "Ctrl+C recupera la máxima mejora sin protección");
            var time = DateTime.UtcNow;
            var session = new PlaySession();
            session.Record("Test",10000,time.AddHours(-1));
            session.ResetAt(time);
            session.Record("Test",10050,time.AddSeconds(-2));
            Ok(session.WaitingForBaseline && session.Hourly == null,"ignora importación anterior al reinicio");
            session.Record("Test",10100,time.AddSeconds(1));
            Ok(!session.WaitingForBaseline && session.Rate == null && session.Gain == 0,"primera lectura no incluye XP previa");
            session.Record("Test",10200,time.AddSeconds(61));
            Ok(session.Rate == 6000 && session.Gain == 100,"XP desde la nueva referencia");
            var xp = LevelCurve.Start[50];
            session.Record("Live",xp,time.AddHours(-1));
            session.ResetAt(time.AddSeconds(-5));
            session.RecordLive(.05,xp,time.AddSeconds(-4));
            session.RecordLive(.05,xp,time.AddSeconds(-2));
            Ok(session.LiveNow && !session.WaitingForBaseline && session.CurrentGain == 0 && session.Rate == null,"la primera lectura de barra también fija la referencia");
            var fresh = session.Experience.Value;
            session.ResetAt(time);
            session.Record("Live",fresh+60,time.AddMinutes(1));
            Ok(session.Rate == 3600,"el reinicio con barra reciente conserva la XP y reinicia el reloj");

            var path = Path.GetTempFileName();
            try
            {
                var reader = new ZoneLog();
                File.WriteAllText(path,"[INFO] Generating level 82 area \"MapDunes\" with seed 42\n[INFO] : Live ha muerto.\n");
                foreach(var line in reader.Read(path)) session.Enter(line);
                Ok(session.InMap && session.Recent.First().deaths == 0,"no cuenta muertes históricas");
                File.AppendAllText(path,"[INFO] : Live ha muerto.\r\n[INFO] : Otro ha muerto.\n[INFO] : Live has been slain.\n[INFO] : Otro has been slain.\n[INFO] : Live ha mu");
                foreach(var line in reader.Read(path)) session.Enter(line);
                Ok(session.Recent.First().deaths == 2,"muertes propias en español e inglés");
                File.AppendAllText(path,"erto.\n");
                foreach(var line in reader.Read(path)) session.Enter(line);
                Ok(session.Recent.First().deaths == 3 && reader.Read(path).Length == 0,"mensaje partido cuenta una sola vez");
            }
            finally { File.Delete(path); }

            string query = Json.Write(new { query=new { stats=new[] { new { type="and", filters=new[] {
                new { id="explicit.stat_1", value=new { min=50 } } } } } } });
            Node Rows(int valid, bool ambiguous=false) => Json.Read(Json.Write(new {
                result=Enumerable.Range(0,4).Select(i=>new {
                    item=new { baseType="Ring",rarity="Magic",explicitMods=new[] { new { hash="stat.explicit.stat_1",
                        description=ambiguous?"+50 to 90":i<valid?"+60 to maximum Life":"+40 to maximum Life" } } },
                    listing=new {account=new {name="seller"+i},price=new {amount=10,currency="exalted"},indexed=time.AddHours(-1).ToString("o")}
                }).ToArray()
            }));
            foreach (int n in new[]{0,2,4})
            {
                SaleSignal seen=null;
                double? price=null;
                var report=MarketQuote.Sample(Rows(n),"Ring","Magic","Afijos 1/1",body:query,observed:v=>price=v,signal:v=>seen=v);
                Ok(report.Contains(n+"/4") && report.Contains(n==4?"confianza media":"baja confianza") &&
                    seen.Partial==(n!=4) && seen.Reliable==(n==4) && (n==4?price==10:price==null),"muestra verificada "+n+"/4");
                price=null;
                MarketQuote.Sample(Rows(n),"Ring","Magic","Afijos 1/1",body:query,observed:v=>price=v);
                Ok(n==4?price==10:price==null,"mismo criterio sin señal "+n+"/4");
            }
            double? amount=null;
            MarketQuote.Sample(Rows(4,true),"Ring","Magic","Afijos 1/1",body:query,observed:v=>amount=v);
            Ok(!amount.HasValue,"rango ambiguo no alimenta el valor observado");
            var multiple=Json.Write(new { query=new {stats=new object[]{
                new {type="count",value=new {min=1},filters=new[]{new {id="explicit.stat_1"},new {id="explicit.stat_2"}}},
                new {type="and",filters=new[]{new {id="explicit.stat_3"}}}
            }}});
            MarketQuote.Sample(Rows(4),"Ring","Magic","Afijos",body:multiple,observed:v=>amount=v);
            Ok(!amount.HasValue,"la alternativa de crafting no reemplaza los afijos obligatorios");
        }
    }
}
