using System;
using System.IO;
using System.Linq;

namespace PobOverlay
{
    static class Tests
    {
        static int failed, total;
        static void Ok(bool ok, string what) { total++; if (!ok) failed++; Console.WriteLine((ok ? "  ok   " : "  FALLA ") + what); }
        static string Search(string name) => Json.Write(new { query = new { type = "Ruby Ring" }, display_name = name });

        static int Main()
        {
            {
                Lang.English = true;
                Node Mods(int amount, int count) => Json.Read(Json.Write(new {
                    item = new { corrupted=false },
                    mods = Enumerable.Range(1,count).Select(i=>new { kind="explicit",ids=new[]{"explicit.stat_"+i},value=amount }).ToArray()
                }));
                var exact = MarketQuote.Query("Gold Ring","Rare",Mods(100,4),false,out var label);
                var group = Json.Read(exact)["query"]["stats"].First();
                var roll = group["filters"].First()["value"];
                Ok(group["type"].Text=="and" && roll["min"].Int==85 && roll["max"].Int==115,"afijos obligatorios y margen de 15%");
                var loose = Json.Read(MarketQuote.Query("Gold Ring","Rare",Mods(100,4),true,out label))["query"]["stats"].First();
                Ok(loose["value"]["min"].Int==3 && loose["filters"].First()["value"]["min"].Int==75,"amplía sin perder la mayoría de afijos");
                Ok(exact!=MarketQuote.Query("Gold Ring","Rare",Mods(50,4),false,out label),"la caché distingue los valores");
                Ok(MarketQuote.Query("Gold Ring","Rare",Mods(50,1),true,out label)==null,"no tasa un raro por la base");
                var magic = Json.Read(MarketQuote.Query("Heavy Belt","Magic",Mods(2,2),true,out label))["query"]["stats"].First();
                Ok(magic["type"].Text=="and" && magic["filters"].Count==2,"los dos afijos mágicos siguen obligatorios");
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
            Console.WriteLine(failed == 0 ? "TODO OK (" + total + ")" : "FALLARON " + failed + " de " + total);
            return failed == 0 ? 0 : 1;
        }
    }
}
