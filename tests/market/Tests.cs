using System;
using System.IO;
using System.Linq;

namespace PobOverlay
{
    static partial class Tests
    {
        static int failed, total;
        static void Ok(bool ok, string what) { total++; if (!ok) failed++; Console.WriteLine((ok ? "  ok   " : "  FALLA ") + what); }
        static string Search(string name) => Json.Write(new { query = new { type = "Ruby Ring" }, display_name = name });

        static int Main()
        {
            TestShopping();
            TestCorrections();
            TestSpanish();
            const string rest = "\r\n--------\r\nNivel: 80\r\n--------\r\n+45\r\n";
            Ok(GameText.IsForeignItem("Clase de objeto: Cinturones\r\nRareza: Raro\r\nNombre" + rest), "item del juego en español");
            Ok(GameText.IsForeignItem("Classe do Item: Cintos\r\nRaridade: Raro\r\nNome" + rest), "item del juego en portugués");
            Ok(GameText.IsForeignItem("物品类别：腰带\n稀有度：稀有\n名" + rest), "item con dos puntos anchos");
            const string english = "Item Class: Belts\r\nRarity: Rare\r\nName" + rest;
            Ok(GameText.IsItem(english) && !GameText.IsForeignItem(english), "item en inglés");
            Ok(!GameText.IsForeignItem("hola: qué tal\r\nvendo cinturón") && !GameText.IsForeignItem("https://x.com") && !GameText.IsForeignItem(""), "otros textos copiados se ignoran");
            {
                Lang.English = true;
                var weightedBody=MarketQuote.BatchBody(Json.Write(new {
                    stats=new object[]{new{type="and",filters=new[]{new{id="required"}}},
                        new{type="weight",value=new{min=100},filters=Enumerable.Range(0,30).Select(i=>new{id=i.ToString()}).ToArray()}},
                    filters=new{trade_filters=new{filters=new{price=new{max=10}}}}
                }),out bool reduced);
                var limited=Json.Read(weightedBody);
                Ok(reduced && limited["query"]["stats"].Count==1 &&
                    limited["query"]["stats"].First()["filters"].First()["id"].Text=="required" &&
                    limited["query"]["filters"]["trade_filters"]["filters"]["price"]["max"].Int==10 &&
                    limited["sort"]["price"].Text=="asc","recortar solo pesos y mantener presupuesto y requisitos");
                var offer = MarketItem.Parse(Json.Read(Json.Write(new {
                    item = new { name="Ember",baseType="Ruby Ring",rarity="Rare",ilvl=80,
                        implicitMods=new[]{new {description="+29% to [Resistances|Fire Resistance]"}},
                        explicitMods=new[]{"+125 to maximum Life"} },
                    listing=new { price=new {amount=5,currency="chaos"} }
                })));
                Ok(offer.Text.Contains("+29% to Fire Resistance (implicit)") && offer.Text.Contains("+125 to maximum Life") && offer.Price.Amount==5,"anuncio con etiquetas y valores originales");
                Ok(MarketItem.Parse(Json.Read("{}"))==null,"ignorar anuncios sin importe");
                MarketResult TestGain(double points,double? cost)=>new MarketResult { Change=Json.Read(Json.Write(new{score=points})),Cost=cost };
                var groupRows=new[]{ TestGain(2,10),TestGain(1.5,3),TestGain(-2,500),TestGain(-1,1),TestGain(3,null) };
                Ok(MarketResult.Sort(groupRows,0).Select(x=>x.Gain).SequenceEqual(new double[]{1.5,2,3,-1,-2}),"rentabilidad, sin conversión y pérdidas");
                Ok(MarketResult.Sort(groupRows,1).First().Gain==3 && MarketResult.Sort(groupRows,2).First().Gain==-1,"orden local por mejora o precio");
                Ok(MarketQuote.Candidates("Standard","{}",()=>false).GetAwaiter().GetResult().batch==null,"cancelar antes de consultar");
                Node Mods(int amount, int count) => Json.Read(Json.Write(new {
                    item = new { corrupted=false },
                    mods = Enumerable.Range(1,count).Select(i=>new { kind="explicit",ids=new[]{"explicit.stat_"+i},value=amount }).ToArray()
                }));
                var exact = MarketQuote.Query("Gold Ring","Rare",Mods(100,4),out var label);
                var group = Json.Read(exact)["query"]["stats"].First();
                var roll = group["filters"].First()["value"];
                Ok(group["type"].Text=="count" && group["value"]["min"].Int==2 && roll["min"].Int==75 && !roll["max"].Exists,"dos de cuatro sin techo de valor");
                Ok(exact!=MarketQuote.Query("Gold Ring","Rare",Mods(50,4),out label),"la caché distingue los valores");
                Ok(MarketQuote.Query("Gold Ring","Rare",Mods(50,1),out label)==null,"no tasa un raro por la base");
                var magic = Json.Read(MarketQuote.Query("Heavy Belt","Magic",Mods(2,2),out label))["query"]["stats"].First();
                Ok(magic["type"].Text=="and" && magic["filters"].Count==1 && label.Contains("partial"),"magia exige un afijo y marca estimación parcial");
                var six=Json.Read(Json.Write(new {mods=new[]{"Accuracy","Mana","Thorns","Quality","maximum Life","Movement Speed"}.Select((text,i)=>new{kind="explicit",ids=new[]{"explicit.stat_"+i},text,value=100}).ToArray()}));
                var selected=Json.Read(MarketQuote.Query("Boots","Rare",six,out _))["query"]["stats"].First()["filters"];
                Ok(selected.Count==4 && selected.Any(x=>x["id"].Text=="explicit.stat_5") && selected.Any(x=>x["id"].Text=="explicit.stat_4"),"prioriza velocidad y vida sobre afijos secundarios");
                var bow=MarketQuote.Header("Physical Damage: 26-140\nAttacks per Second: 1.55\nItem Level: 80","Crossbows","Siege Crossbow");
                var normal=Json.Read(MarketQuote.Query("Siege Crossbow","Normal",bow,out _))["query"]["filters"];
                Ok(normal["type_filters"]["filters"]["ilvl"]["min"].Int==80 && normal["equipment_filters"]["filters"]["dps"]["min"].Number==128.65 && normal["type_filters"]["filters"]["category"]["option"].Text=="weapon.crossbow","base gris con DPS, categoría y nivel");
                var mask=MarketQuote.Header("Evasion Rating: 199 (augmented)\nEnergy Shield: 64\nItem Level: 80","Helmets","The Three Dragons");
                var unique=Json.Read(MarketQuote.Query("Solid Mask","Unique",mask,out _))["query"];
                var def=unique["filters"]["equipment_filters"]["filters"];
                Ok(unique["name"].Text=="The Three Dragons" && unique["type"].Text=="Solid Mask" && def["ev"]["min"].Int==199 && def["es"]["min"].Int==64 && !unique["filters"]["type_filters"]["filters"]["ilvl"].Exists,"único por nombre, base y ambas defensas");
                var local=Json.Read(Json.Write(new{result=Enumerable.Range(1,7).Select(i=>new{
                    item=new{baseType="Gold Ring",rarity="Rare",explicitMods=Enumerable.Range(1,i<=4?2:5).Select(k=>new{hash="stat.explicit.stat_"+k,description="+100 to maximum Life"}).ToArray()},
                    listing=new{price=new{amount=i<=4?1:20,currency="exalted"},account=new{name="s"+i}}}).ToArray()}));
                var close=MarketQuote.Sample(local,"Gold Ring","Rare","Min. 2/4 partial",body:exact,localMods:Mods(100,5));
                Ok(close.Contains("20 ex") && close.Contains("3/7"),"prefiere tres comparables más próximos de la misma tanda");
                int searches=0,fetches=0;
                Node Transport(string path,string payload)
                {
                    if(path.StartsWith("search/"))
                    {
                        searches++;
                        return Json.Read(Json.Write(new {id="sample",total=1,result=new[]{"abc"}}));
                    }
                    fetches++;
                    return Json.Read(Json.Write(new {result=new[]{new {item=new {baseType="Gold Ring",rarity="Rare"},listing=new{price=new{amount=2,currency="exalted"}}}}}));
                }
                for(int i=0;i<2;i++)
                    Ok(MarketQuote.Check("Test","Gold Ring","Rare",()=>true,Mods(100,6),request:Transport).GetAwaiter().GetResult().Contains("2 ex"),"muestra pequeña y repetida");
                Ok(searches==1 && fetches==1,"una búsqueda y una lectura incluso con un solo anuncio");
                var miss=MarketQuote.Check("Test","Gold Ring","Magic",()=>true,Json.Read("{\"backgroundCraft\":true,\"craftTarget\":true,\"craftBatch\":true}"),request:Transport).GetAwaiter().GetResult();
                Ok(miss==null && searches==1,"el crafting de Ctrl+C no consulta el mercado");
                Node Empty(string path,string payload){ searches++;return Json.Read("{\"total\":0,\"result\":[]}"); }
                for(int i=0;i<2;i++)MarketQuote.Check("Test","Ring","Magic",()=>true,Mods(10,2),request:Empty).GetAwaiter().GetResult();
                Ok(searches==2 && fetches==1,"sin anuncios no descarga ni amplía y conserva el resultado");
            }
            {
                Node Rows(params (string user, double price,string currency)[] offers) => Json.Read(Json.Write(new {
                    result=offers.Select(o=>new {item=new {baseType="Gold Ring",rarity="Rare"},listing=new {
                        account=new {name=o.user},price=new {amount=o.price,currency=o.currency}
                    }}).ToArray()
                }));
                string Price(Node n,Func<string,double?> rate=null) => MarketQuote.Sample(n,"Gold Ring","Rare","Mods",rate);
                string repeated=Price(Rows(("a",1,"exalted"),("a",1,"exalted"),("a",1,"exalted"),("b",10,"exalted"),("c",12,"exalted")));
                Ok(repeated.Contains("≈ 10 ex") && repeated.Contains("3 sellers") && repeated.Contains("From 1 ex"),"una observación por vendedor y mínimo visible");
                var mixed=Rows(("a",1,"divine"),("b",40,"exalted"),("c",50,"exalted"),("d",60,"exalted"),("e",1,"divine"));
                Ok(Price(mixed,c=>100).Contains("≈ 60 ex"),"convierte monedas antes de calcular la mediana");
                Ok(Price(mixed).Contains("div") && Price(mixed).Contains("ex"),"sin tasa separa las monedas");
                Ok(Price(Rows(("one",7,"chaos"))).Contains("low confidence"),"una oferta no da confianza");
                Ok(Price(Rows()).Contains("No comparable"),"sin precios");
                var now=DateTimeOffset.UtcNow;
                SaleSignal ReadAsks(int n,double amount,int hours)=>SaleSignal.Read(Enumerable.Range(0,n).Select(i=>(i.ToString(),amount,now.AddHours(-hours).ToString("O"))),false,now);
                var cheap=ReadAsks(8,1,60);
                Ok(cheap.Crowded && cheap.Stale && !cheap.TryList,"ofertas baratas estancadas");
                Ok(!ReadAsks(3,10,1).TryList && ReadAsks(6,10,1).TryList,"precio orientativo con muestra suficiente");
                SaleSignal wide=null;double? observed=null;
                MarketQuote.Sample(Rows(("a",1,"exalted"),("b",1,"exalted"),("c",2,"exalted"),("d",100,"exalted")),"Gold Ring","Rare","Mods",observed:v=>observed=v,signal:s=>wide=s);
                Ok(wide.Spread && !wide.TryList && !observed.HasValue,"1 a 100 ex no genera precio de venta");
                var oldRows=Json.Read(Json.Write(new {result=Enumerable.Range(0,6).Select(i=>new {item=new {baseType="Gold Ring",rarity="Rare"},listing=new {indexed=now.AddDays(-4).ToString("O"),account=new {name=i.ToString()},price=new {amount=8,currency="exalted"}}}).ToArray()}));
                MarketQuote.Sample(oldRows,"Gold Ring","Rare","Mods",observed:v=>observed=v);
                Ok(!observed.HasValue,"no usar precios viejos como venta fiable");
                var strategy=new CraftRoute{Cost=1};
                var priced=new CraftBatch{Price=10,Sale=ReadAsks(6,10,1),Bands=new[]{new CraftBand{Percent=50}}};
                strategy.Batches.Add(priced);
                Ok(strategy.LiquidMargin(2)==2,"margen del orbe con resultados sin tasar a cero");
                priced.Sale=ReadAsks(6,10,55);
                Ok(strategy.LiquidMargin(2)==null,"un afijo caro estancado no justifica gastar");
                var recentOffers=new[]{(2d,"chaos"),(34d,"exalted"),(35d,"exalted"),(34d,"exalted"),(36d,"exalted"),(10d,"divine")};
                Node CurrencyRows(int hours)=>Json.Read(Json.Write(new {result=recentOffers.Select((p,i)=>new {item=new {baseType="Gold Ring",rarity="Rare"},listing=new {indexed=now.AddHours(-hours).ToString("O"),account=new {name=i.ToString()},price=new {amount=p.Item1,currency=p.Item2}}}).ToArray()}));
                SaleSignal card=null;
                double? Fx(string c)=>c=="chaos"?14.309:279.8;
                MarketQuote.Sample(CurrencyRows(2),"Gold Ring","Rare","Mods",Fx,signal:v=>card=v);
                Ok(card.Minimum.Label=="2 chaos" && card.Maximum.Label=="10 div" && card.Recommended?.Label=="34 ex","monedas originales y grupo reciente");
                MarketQuote.Sample(CurrencyRows(2),"Gold Ring","Rare","Min. 4/5 partial",Fx,signal:v=>card=v);
                Ok(card.Recommended==null && card.Maximum.Coin=="divine","sin recomendación en coincidencias parciales");
                MarketQuote.Sample(CurrencyRows(70),"Gold Ring","Rare","Mods",Fx,signal:v=>card=v);
                Ok(card.Recommended==null,"sin recomendación con anuncios antiguos");
                var session=new PlaySession();
                DateTime start=new DateTime(2026,1,1);
                session.Record("A",100,start);session.Record("A",200,start.AddSeconds(30));
                Ok(session.Hourly==null,"no extrapola al iniciar");
                session.Record("A",300,start.AddMinutes(2));
                Ok(session.Hourly==6000 && session.Gain==200,"experiencia por hora");
                session.Enter("Generating level 70 area \"MapDunes\" with seed 42");
                session.Tick(5,true);session.Tick(4,false);
                session.Enter("Generating level 10 area \"Hideout\" with seed 99");
                session.Tick(5,true);
                Ok(!session.InMap && session.Current==5,"el refugio y segundo plano no cuentan");
                session.Enter("Generating level 70 area \"MapDunes\" with seed 42");
                session.Enter("[INFO Client 123] : A has been slain.");
                session.Enter("[INFO Client 123] : Other has been slain.");
                session.Enter("Generating level 70 area \"MapDunes\" with seed 42");
                Ok(session.Recent.First().deaths==1 && session.Recent.First().returns==1,"muertes propias y reingresos sin duplicados");
                session.Tick(3,true);
                session.Enter("Generating level 70 area \"MapDunes\" with seed 55");
                session.Tick(2,true);
                Ok(session.Maps==2 && session.Average==5,"volver por portal no duplica mapas");
                session.SuspendMap();
                session.Tick(4,true);
                Ok(!session.InMap && session.Current==2,"suspende sin sumar tiempo");
                session.Record("B",400,start.AddMinutes(3));
                Ok(session.Maps==0 && session.Hourly==null,"cambio de personaje");
                var rules=new[]{MapRules.Dangerous,"critical hit>=30",MapRules.Worth};
                string stone="Item Class: Waystones\nRarity: Rare\nStone\nPlayers cannot regenerate life\n32% increased critical hit chance\n25% increased pack size";
                string alerts=MapRules.Review(stone,rules,true);
                Ok(alerts.Contains("Danger") && alerts.Contains("Warning") && alerts.Contains("Wanted"),"las tres clases de alerta");
                Ok(!MapRules.Matches("20% increased critical hit chance",rules[1]),"umbral por build");
                Ok(MapRules.Review(stone+"\nUnidentified",rules,true).Contains("unknown"),"mapa sin identificar");
                Ok(MapRules.Matches("20% chance to deal 60% extra damage","extra damage>=50"),"elige el valor del daño");
                Ok(!MapRules.Matches("60% chance to deal 20% extra damage","extra damage>=50"),"ignora la probabilidad");
                Ok(MapRules.Matches("3,5% critical hit","critical hit>=3.4") && !MapRules.Matches("-12% critical hit","critical hit>=10"),"decimales y signo");
                var projected=Json.Read(Json.Write(new {summary=new {fire=75,chaos=20},resistTotals=new {fire=85},act=new {value=-20,options=new[]{new {value=-60}}}}));
                Ok(MapRules.Project(projected,"fire")==45 && MapRules.Project(projected,"chaos")==20,"descuenta penalización sobre el total");
                var ring=Json.Read(Json.Write(new {explicits=new[]{"+25% to Fire Resistance","+8% to all Elemental Resistances"}}));
                Ok(MapRules.Contribution(ring,"fire")==33 && MapRules.Contribution(ring,"chaos")==0,"bonos al reemplazar");
                Ok(MapRules.Review(stone+"\nExtra damage as Fire",rules,true,projected).Contains("burst risk"),"peligros combinados");
                string file=Path.GetTempFileName();
                try
                {
                    var log=new ZoneLog();
                    File.WriteAllText(file,"[DEBUG] Generating level 1 area old\n[CHAT] ignored\n[DEBUG] Generating level 2 area new\n");
                    Ok(log.Read(file).Single().EndsWith("new") && log.Read(file).Length==0,"inicio y lectura incremental");
                    File.AppendAllText(file,"[INFO Client 123] : A has been slain.\n[INFO Client 123] : test\n");
                    Ok(log.Read(file).Single().EndsWith("slain."),"descarta mensajes ajenos a la sesión");
                    File.AppendAllText(file,"[DEBUG] Generating level 3");
                    Ok(log.Read(file).Length==0,"espera una línea completa");
                    File.AppendAllText(file," area final\n");
                    Ok(log.Read(file).Single().EndsWith("final"),"reconstruye la transición");
                }
                finally { File.Delete(file); }
            }
            {
                var levels=LevelCurve.Start;
                Ok(Enumerable.Range(1,100).All(i=>LevelCurve.Level(levels[i])==i),"umbrales de nivel");
                Ok(LevelCurve.Eta(levels[61],levels[62]-levels[61]).StartsWith("1 h"),"tiempo hasta subir");
                var live=new LiveProgress();
                var now=DateTime.UtcNow;
                Ok(!live.Accept(.1,levels[20],now) && live.Accept(.101,levels[20],now),"dos lecturas estables");
                Ok(!live.Accept(.9,levels[20],now) && !live.Accept(null,levels[20],now),"ignora saltos");
                var session=new PlaySession();
                session.Record("Test",levels[50],now);
                session.Enter("[INFO] : Other (Ranger) is now level 51");
                Ok(session.Baseline==levels[50],"ignora otro personaje");
                session.Enter("[INFO] : Test (Ranger) is now level 51");
                Ok(session.Baseline==levels[51] && session.Experience==levels[50],"avanza solo la referencia de lectura");
                session.Record("Other",levels[10],now);
                Ok(session.Baseline==levels[10],"reinicia al cambiar");
                var marks=Enumerable.Repeat(100d,1536).ToArray();
                var light=Enumerable.Range(0,1536).Select(i=>i<650?135d:30d).ToArray();
                var warm=light.Select(x=>x>100?.3:0).ToArray();
                Ok(!BarRead.Fraction(light,warm,marks).HasValue,"sin marcas");
                for(int j=1;j<=19;j++) marks[(int)Math.Round(1536*(.5+(j-10)*.0503))]=20;
                Ok(Math.Abs((BarRead.Fraction(light,warm,marks)??0)-.423)<.02,"barra simulada");
                Ok(StashGroups.Build(new[]{"Fire","fire","Ice",new string('a',48)}).SequenceEqual(new[]{"fire|ice",new string('a',48)}),"agrupa sin cortar");
                var state=Json.Read(Json.Write(new {summary=new {cold=44},resistCaps=new {cold=65}}));
                Ok(MapRules.Review("a\nb\nc\nExtra damage as Cold",new[]{"","",""},true,state).Contains("44 / 65"),"resistencia según personaje");
                var rows=Json.Read(Json.Write(new {result=new[]{14,2}.Select(n=>new {item=new {baseType="Ring",rarity="Magic",explicitMods=new[]{new {hash="stat.explicit.stat_1",description="+"+n+"% to Cold Resistance"}}},listing=new {price=new {amount=1}}}).ToArray()}));
                var body=Json.Write(new {query=new {stats=new[]{new {filters=new[]{new {id="explicit.stat_1",value=new {min=10,max=15}}}}}}});
                Ok(MarketQuote.Coverage(rows,body,"Ring","Magic").EndsWith("1/2"),"verifica valores");
            }
            {
                var spear=Json.Write(new {name="Tyranny's Grip",type="Ironhead Spear",stats=new[]{new {type="and",filters=new object[0]}}});
                var q=MarketSaves.MappingQuery(spear,"Weapon 1");
                var savedSpear=Json.Read(MarketSaves.FromQuery(q,"PoB Arma"));
                Ok(savedSpear["query"]["type"].Text=="Runemastered Ironhead Spear" && savedSpear["query"]["stats"].First()["filters"].Count==2 && savedSpear["sort"]["statgroup.0"].Text=="desc","lanza de mapas con pesos y base correcta");
                Ok(!MarketSaves.EarlyMapping(Json.Write(new {name="Campaign"})),"no aplicar pesos de mapas en campaña");
            }
            {
                var bounds=CraftDeal.Interval(5,10);
                Ok(Math.Abs(bounds.low-23.6593)<.001 && Math.Abs(bounds.high-76.3407)<.001,"Wilson 5/10");
                Ok(CraftDeal.Interval(0,10).low==0 && CraftDeal.Interval(0,10).high>27 && CraftDeal.Interval(10,10).high==100,"incertidumbre incluso sin fallos o aciertos");
                Ok(CraftDeal.AtLeastOne(50,3)==87.5 && CraftDeal.AtLeastOne(0,500)==0,"intentos independientes");
                Ok(CraftDeal.Risk(10,4,30,8)==70 && CraftDeal.Risk(10,4,30,11)==100 && CraftDeal.Risk(10,4,30,4)==0,"riesgo según costo de oportunidad");
                Ok(CraftDeal.Profit(20,2,50,8)==3 && CraftDeal.Profit(20,2,0,8)==-6,"margen frente a vender ahora");
                var query=MarketQuote.Query("Gold Ring","Normal",Json.Read("{\"craftLevel\":80}"),out _);
                Ok(Json.Read(query)["query"]["filters"]["type_filters"]["filters"]["ilvl"]["min"].Int==80,"bases de nivel 80");
                var pob=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Path of Building Community (PoE2)");
                if(File.Exists(Path.Combine(pob,"Data","ModItem.lua")))
                {
                    var data=new CraftData(pob);
                    string normal="Item Level: 80";
                    string magic=normal+"\n{ Prefix Modifier \"Virile\" (Tier: 1) }\n+134(120-139) to maximum Life";
                    var first=data.Inspect(normal,"Gold Ring","Normal");
                    var second=data.Inspect(magic,"Gold Ring","Magic");
                    var plain=data.Inspect("Item Class: Rings\nRarity: Magic\nVirile Gold Ring\n--------\nItem Level: 80\n--------\n+134 to maximum Life","Gold Ring","Magic");
                    Ok(plain.Inferred && plain.CanPlan && plain.Prefix==1 && plain.Next=="Orb of Augmentation","Ctrl+C simple");
                    Ok(!data.Inspect(normal+"\n--------\n+134 to maximum Life\nunknown","Gold Ring","Rare").CanPlan,"no inventar afijos");
                    var basket=Json.Read(Json.Write(new {craftTarget=true,craftBatch=true,craftLevel=80,outcomes=new[]{new {hash="123",min=120,max=139},new {hash="456",min=30,max=38}}}));
                    var any=Json.Read(MarketQuote.Query("Gold Ring","Magic",basket,out _))["query"]["stats"].First();
                    Ok(any["type"].Text=="count" && any["filters"].Count==2 && any["value"]["min"].Int==1,"mercado por conjunto");
                    var coeFile=Environment.GetEnvironmentVariable("POB_TEST_COE");
                    if(!string.IsNullOrEmpty(coeFile)){
                        var coe=new CraftWeights(File.ReadAllText(coeFile));
                        var odds=coe.Chances(first,first.Next);
                        var life=first.Pool.Single(x=>x.Group=="IncreasedLife" && x.Level==54);
                        var exact=coe.Chances(first,first.Next,true);
                        var route=CraftRoute.Create(first,first.Next,exact,0);route.Cost=1;
                        Ok(exact.Values.Sum()<=100.00001 && exact[life.Id]==odds[life.Id] && route.Batches.Count>1,"pesos sin solapamiento");
                        route.Reference=4;
                        Ok(route.Estimate(2)==1 && route.Margin(2)==null,"referencia separada del margen confirmado");
                        foreach(var b in route.Batches)b.Price=10;
                        Ok(route.Coverage>10 && route.Coverage<=100.00001 && Math.Abs(route.Margin(2).Value-(route.Coverage/10-3))<.00001,"margen agregado");
                        Ok(odds!=null && odds.ContainsKey(life.Id) && Math.Abs(odds[life.Id]-100000.0/158350)<.000001,"CoE Gold Ring ilvl80");
                        Ok(coe.Chances(second,second.Next)?.Count>0 && !coe.Chances(second,second.Next).ContainsKey(life.Id),"CoE augmentation");
                        var belt=data.Inspect(normal,"Heavy Belt","Normal");
                        Ok(coe.Chances(belt,belt.Next)?.Count>0,"CoE Heavy Belt");
                    }
                    var added=first.Addition(second,first.Next);
                    Ok(added!=null && first.Meets(added,added) && second.Addition(second,second.Next)==null,"detección de intento y duplicado");
                    Ok(first.Addition(data.Inspect(magic.Replace("80","81"),"Gold Ring","Magic"),first.Next)==null,"no mezclar niveles");
                    Ok(second.Legal(second.Next).All(m=>m.Side=="Suffix") && second.Legal("Regal Orb").Any(m=>m.Side=="Prefix"),"huecos por tipo de orbe");
                    Ok(added.Hash!="" && first.Recipe(first.Next,added)!=second.Recipe(second.Next,added),"receta aislada y hash de vida");
                    Ok(first.Next=="Orb of Transmutation" && first.Pool.Count>20,"normal de nivel 80");
                    Ok(second.Next=="Orb of Augmentation" && second.Prefix==1 && second.Rolls.First().mod.Tier==1,"prefijo T1 y siguiente orbe");
                    Ok(!second.Available.Any(x=>x.Group=="IncreasedLife") && second.Options.All(x=>x.mod.Group!="IncreasedLife"),"bloqueo por grupo de vida");
                    data.Inspect(normal,"Sleek Jacket","Normal");
                    Ok(second.Rolls.First().mod.Tier==1 && second.Rolls.First().mod.TargetMin==120,"tiers independientes entre bases");
                    var target=Json.Read(Json.Write(new {craftLevel=80,craftTarget=true,mods=new[]{new {kind="explicit",ids=new[]{"explicit.stat_3299347043"},value=120,craftMinimum=true}}}));
                    var request=Json.Read(MarketQuote.Query("Gold Ring","Magic",target,out _))["query"];
                    var span=request["stats"].First()["filters"].First()["value"];
                    Ok(span["min"].Int==120 && !span["max"].Exists && request["filters"]["misc_filters"]["filters"]["ilvl"]["min"].Int==80,"conserva el mínimo objetivo y el nivel");
                    Ok(second.Options.Count>0,"esencias compatibles");
                    Ok(!data.Inspect(magic+"\nCorrupted","Gold Ring","Magic").CanPlan,"corrupto");
                    Ok(!data.Inspect(normal,"Gold Ring","Rare").CanPlan,"raro sin detalle");
                    Ok(!data.Inspect(normal,"Gold Ring","Unique").CanPlan,"único");
                    Ok(!data.Inspect(magic.Replace("80","20"),"Gold Ring","Magic").CanPlan,"ilvl insuficiente");
                    Ok(data.Inspect(normal,"Rattling Sceptre","Normal").CanPlan,"cetro para esbirros");
                    var full=data.Inspect(magic+"\n{ Suffix Modifier \"of the Seal\" }\n+8% to Cold Resistance","Gold Ring","Magic");
                    Ok(full.Next=="Regal Orb","mágico con los dos afijos");
                    Ok(!data.Inspect(magic.Replace("Virile","Unknown"),"Gold Ring","Magic").CanPlan,"afijo no verificado");
                }
            }
            var dir = Path.Combine(Path.GetTempPath(), "pob-market-" + Guid.NewGuid().ToString("N"));
            var backups = dir + "-backups";
            string At(int i) => Path.Combine(dir, "TradeMarketSearch" + i + ".data");
            try
            {
                Ok(MarketSaves.Write(dir, new[] { Search("PoB Casco"), Search("PoB Botas") }) == 2 && File.Exists(At(0)) && File.Exists(At(1)), "crea la carpeta y guarda");
                File.Delete(At(0));
                File.WriteAllText(At(0), Search("mia"));
                File.WriteAllText(At(2), "{ roto");
                File.WriteAllText(At(3), "");
                File.WriteAllText(At(5), Json.Write(new { display_name = "PoBre" }));
                File.WriteAllText(At(6), Search("PoB favorito manual"));
                string mine = File.ReadAllText(At(0));
                Ok(MarketSaves.Write(dir, new[] { Search("PoB A"), Search("PoB B") }) == 2, "guarda con lugares ocupados");
                Ok(File.ReadAllText(At(0)) == mine && File.ReadAllText(At(2)) == "{ roto" && File.ReadAllText(At(3)) == "" && File.ReadAllText(At(5)).Contains("PoBre") && File.ReadAllText(At(6)).Contains("PoB favorito manual"), "no toca lo del jugador ni lo que no se entiende");
                Ok(File.ReadAllText(At(1)).Contains("PoB A") && File.ReadAllText(At(4)).Contains("PoB B"), "usa los lugares libres");
                Ok(MarketSaves.Write(dir, Enumerable.Range(0, 30).Select(i => Search("PoB " + i))) == 15 && Directory.GetFiles(dir).Length == 20, "no pasa de 20");
                Ok(File.ReadAllBytes(At(1))[0] == '{', "sin BOM");
                MarketSaves.Clear(dir);
                Ok(Directory.GetFiles(dir).Length == 5 && File.ReadAllText(At(0)) == mine && File.Exists(At(6)), "quitar saca solo los nuestros");
                for (int i = 0; i < 13; i++) MarketSaves.Add(dir, "PoB Casco " + i, Search("PoB Casco " + i));
                MarketSaves.Add(dir, "PoB Buscar Arma", Search("PoB Buscar Arma"));
                MarketSaves.Add(dir, "PoB Buscar Arma", Search("PoB Buscar Arma"));
                Ok(Directory.GetFiles(dir).Length == 19, "repetir una búsqueda reemplaza la anterior");
                MarketSaves.Add(dir, "PoB Buscar Botas", Search("PoB Buscar Botas"));
                MarketSaves.Add(dir, "PoB Buscar Anillo", Search("PoB Buscar Anillo"));
                string all = string.Join(" ", Directory.GetFiles(dir).Select(File.ReadAllText));
                Ok(Directory.GetFiles(dir).Length == 20 && all.Contains("Anillo") && all.Contains("Botas") && !all.Contains("PoB Buscar Arma") && all.Contains("PoB Casco 12"), "lleno: sale la búsqueda nuestra más vieja");
                Ok(MarketSaves.Write(dir, new[] { Search("PoB Guantes") }) == 1 && Directory.GetFiles(dir).Length == 8 && File.ReadAllText(At(0)) == mine, "pasar la guía deja las búsquedas sueltas y lo del jugador");
                System.Collections.Generic.IEnumerable<string> Interrupted()
                {
                    yield return Search("PoB prueba");
                    throw new IOException("interrupción simulada");
                }
                var before = Directory.GetFiles(dir).ToDictionary(f => f, File.ReadAllText);
                bool interrupted = false;
                try { MarketSaves.Write(dir, Interrupted()); } catch (IOException) { interrupted = true; }
                Ok(interrupted && before.Count == Directory.GetFiles(dir).Length &&
                    before.All(p => File.ReadAllText(p.Key) == p.Value) && MarketSaves.HasGuide(dir), "restaura favoritos e índice tras fallo");
                var changed = MarketSaves.Mine(dir).First();
                File.WriteAllText(changed, Search("PoB Casco"));
                MarketSaves.Clear(dir);
                Ok(File.Exists(changed) && File.ReadAllText(changed) == Search("PoB Casco"), "respeta favorito editado aunque tenga nombre de guía");
                var query = Json.Write(new { type = "Ruby Ring", stats = new[] { new { type = "and", filters = new object[0] } } });
                var url = Trade.Url(query, "Test league / ñ");
                var start = Trade.WindowStart("msedge.exe", query, "Test league / ñ");
                Ok(start.FileName == "msedge.exe" && !start.UseShellExecute &&
                    start.Arguments.StartsWith("--app=\"" + url + "\" ") && url.StartsWith("https://www.pathofexile.com/trade2/search/poe2/Test%20league%20%2F%20%C3%B1/"), "ventana de comercio con liga escapada");
                var encoded = url.Substring(url.LastIndexOf('/') + 1).Replace('-', '+').Replace('_', '/');
                using (var data = new MemoryStream(Convert.FromBase64String(encoded)))
                using (var gzip = new System.IO.Compression.GZipStream(data, System.IO.Compression.CompressionMode.Decompress))
                using (var reader = new StreamReader(gzip))
                    Ok(reader.ReadToEnd() == query, "conserva la consulta completa de PoB");
                var w = Json.Read(MarketSaves.FromQuery("{\"stats\":[{\"type\":\"and\",\"filters\":[]},{\"type\":\"weight\",\"value\":{\"min\":0},\"filters\":[{\"id\":\"a\",\"value\":{\"weight\":5.25}}]}],\"filters\":{\"type_filters\":{\"filters\":{\"rarity\":{\"option\":\"nonunique\"}}}}}", "PoB Buscar X"));
                var group = w["query"]["stats"].First();
                Ok(w["query"]["stats"].Count == 1 && group["filters"].First()["value"]["weight"].Number == 5.25 && group["filters"].First()["disabled"].Exists && w["sort"]["statgroup.0"].Text == "desc" && w["query"]["filters"]["type_filters"]["filters"]["rarity"]["disabled"].Exists, "con pesos: ordena por la suma y saca los grupos vacíos");
                var off = Json.Read(MarketSaves.FromQuery("{\"stats\":[{\"type\":\"and\",\"filters\":[{\"id\":\"a\",\"disabled\":true},{\"id\":\"b\"}]}]}", "PoB X"))["query"]["stats"].First()["filters"].ToList();
                Ok(off[0]["disabled"].True && !off[1]["disabled"].True && off[1]["disabled"].Exists, "respeta lo que viene apagado");
                var s = Json.Read(MarketSaves.FromQuery("{\"type\":\"Ruby Ring\",\"stats\":[{\"type\":\"and\",\"filters\":[]}]}", "PoB Buscar X"));
                Ok(s["query"]["stats"].Count == 1 && s["sort"]["price"].Text == "asc" && s["query"]["type"].Text == "Ruby Ring", "sin pesos: ordena por precio");
                Ok(MarketSaves.NameFor("Cinturón", "Fine Belt") == "PoB Cinturon: Fine Belt", "nombre sin tildes");
                Ok(MarketSaves.NameFor("Arma", new string('x', 90)).Length == MarketSaves.MaxName, "nombre corto");

                MarketSaves.Add(dir, "PoB Casco nuevo", Search("PoB Casco nuevo"));
                var unrelated = Path.Combine(dir, "TradeMarketSearch20.data");
                File.WriteAllText(unrelated, "ajustes");
                var registry = Path.Combine(dir, ".pob-overlay", "favorites.json");
                var saved = Enumerable.Range(0, MarketSaves.Places).Select(At).Where(File.Exists)
                    .ToDictionary(f => f, File.ReadAllBytes);
                var registryBytes = File.ReadAllBytes(registry);
                Ok(MarketSaves.CountAll(dir) == saved.Count && saved.ContainsKey(At(0)), "cuenta los favoritos de PoB y los del jugador");
                bool rejected = false;
                try { MarketSaves.ClearAll(dir, Path.Combine(dir, "backup")); }
                catch (IOException) { rejected = true; }
                Ok(rejected && saved.Keys.All(File.Exists), "rechaza la copia dentro del juego sin retirar archivos");
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    bool locked = false;
                    using (File.Open(At(2), FileMode.Open, FileAccess.Read, FileShare.Read))
                        try { MarketSaves.ClearAll(dir, backups); }
                        catch (IOException) { locked = true; }
                    Ok(locked && saved.All(p => File.ReadAllBytes(p.Key).SequenceEqual(p.Value)) &&
                        File.ReadAllBytes(registry).SequenceEqual(registryBytes), "restaura los favoritos si un archivo está en uso");
                }
                string backup = MarketSaves.ClearAll(dir, backups);
                Ok(MarketSaves.CountAll(dir) == 0 && File.ReadAllText(unrelated) == "ajustes" && !File.Exists(registry) &&
                    saved.All(p => File.ReadAllBytes(Path.Combine(backup, Path.GetFileName(p.Key))).SequenceEqual(p.Value)) &&
                    File.ReadAllBytes(Path.Combine(backup, ".pob-overlay", "favorites.json")).SequenceEqual(registryBytes),
                    "vacía todos los favoritos y guarda una copia exacta fuera del juego");
                Ok(MarketSaves.ClearAll(dir, backups) == null, "vaciar un market vacío no genera otra copia");

                MarketSaves.Add(dir, "PoB borrar", Search("PoB borrar"));
                var one = MarketSaves.Mine(dir).First();
                var exact = File.ReadAllBytes(one);
                string oneBackup = MarketSaves.RemoveOne(dir, one, backups);
                Ok(!File.Exists(one) && File.ReadAllBytes(Path.Combine(oneBackup, Path.GetFileName(one))).SequenceEqual(exact), "borra un favorito con copia exacta");
                bool changedRejected = false;
                MarketSaves.Add(dir, "PoB concurrencia", Search("PoB concurrencia"));
                one = MarketSaves.Mine(dir).First();
                File.WriteAllText(one, Search("PoB editado"));
                try { MarketSaves.RemoveOne(dir, one, backups, exact); } catch (IOException) { changedRejected = true; }
                Ok(changedRejected && File.Exists(one), "preserva un favorito modificado durante la confirmación");
                oneBackup = MarketSaves.RemoveOne(dir, one, backups);
                Ok(!File.Exists(one) && File.Exists(Path.Combine(oneBackup, Path.GetFileName(one))), "retira favorito manual con respaldo");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                if (Directory.Exists(backups)) Directory.Delete(backups, true);
            }
            {
                Lang.English=true;
                var instant=DateTime.UtcNow;
                var limits=new System.Net.WebHeaderCollection();
                limits["X-Rate-Limit-Rules"]="ip, account";
                limits["X-Rate-Limit-ip"]="10:5:600,30:60:600";
                limits["X-Rate-Limit-ip-State"]="1:5:0,12:60:0";
                MarketQuote.Limits(limits,200,instant);
                Ok(MarketQuote.WaitReason(instant)==null,"600 como penalidad potencial no inicia bloqueo");
                limits["X-Rate-Limit-ip-State"]="9:5:0,12:60:0";
                MarketQuote.Limits(limits,200,instant);
                Ok(MarketQuote.WaitReason(instant).Contains("Local") && MarketQuote.WaitReason(instant.AddSeconds(7))==null,"espera preventiva distinta del servidor");
                limits["Retry-After"]="497";
                limits["X-Rate-Limit-ip-State"]="11:5:497,13:60:0";
                MarketQuote.Limits(limits,429,instant);
                Ok(MarketQuote.WaitReason(instant).Contains("498 s") && MarketQuote.WaitReason(instant.AddSeconds(498))==null,"respetar espera real más un segundo");
                var temp=Path.GetTempFileName();
                try
                {
                    File.WriteAllLines(temp,new[]{instant.AddSeconds(610).Ticks.ToString(),"0"});
                    MarketQuote.RestorePause(temp);
                    Ok(MarketQuote.WaitReason(instant.AddSeconds(600)).Contains("10 s"),"preserva pausa al reiniciar");
                    limits["Retry-After"]="600";
                    MarketQuote.Limits(limits,429,instant.AddSeconds(600));
                    Ok(File.ReadAllLines(temp)[0]==instant.AddSeconds(1201).Ticks.ToString(),"persiste respuesta HTTP 429");
                }
                finally{File.Delete(temp);}
            }
            Console.WriteLine(failed == 0 ? "TODO OK (" + total + ")" : "FALLARON " + failed + " de " + total);
            return failed == 0 ? 0 : 1;
        }
    }
}
