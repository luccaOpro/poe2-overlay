using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace PobOverlay
{
    /// <summary>Lo que se lee de un item copiado del juego: clase, nombre y cuántos hay en la pila.</summary>
    class ItemText
    {
        public string Class = "", Rarity = "", Name = "";
        public int Stack = 1;

        public static ItemText Parse(string text)
        {
            var lines = (text ?? "").Replace("\r", "").Split('\n');
            var r = new ItemText();
            foreach (var l in lines)
            {
                if (l.StartsWith("Item Class:")) r.Class = l.Substring(11).Trim();
                else if (l.StartsWith("Rarity:")) r.Rarity = l.Substring(7).Trim();
                else if (l.StartsWith("Stack Size:"))
                {
                    var n = new string(l.Substring(11).Split('/')[0].Where(char.IsDigit).ToArray());
                    if (n != "" && int.TryParse(n, out var v)) r.Stack = Math.Max(1, v);
                }
            }
            // El nombre es la tercera línea, después de la clase y la rareza.
            if (lines.Length > 2 && !lines[2].StartsWith("---")) r.Name = lines[2].Trim();
            return r;
        }
    }

    class Price
    {
        public string Name, Type, Base = "";
        /// <summary>En exaltados. ExPerDiv: cuántos exaltados vale un divine (0 si no se sabe).</summary>
        public double Ex, ExPerDiv;
        public double? Week;
        /// <summary>Hay variantes con el mismo nombre: este es el precio más barato.</summary>
        public bool From;

        public string Text => (From ? "desde " : "") + Prices.Format(Ex, ExPerDiv);
        public string Times(int n) => Prices.Format(Ex * n, ExPerDiv);
    }

    /// <summary>
    /// Precios de poe.ninja. Cada tipo se pide por separado, solo cuando hace falta, y se guarda una hora en disco.
    /// El pedido es un GET sin datos del jugador, solo con el User-Agent "PobOverlay".
    /// </summary>
    class Prices
    {
        const string Host = "https://poe.ninja/poe2/api/economy/";
        const int MaxBytes = 3 << 20;
        static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10), Retry = TimeSpan.FromMinutes(1);
        static readonly string Dir = Path.Combine(Settings.Folder, "prices");

        /// <summary>Tipo de poe.ninja, de dónde sale y a qué grupo de la pestaña pertenece.</summary>
        public static readonly (string Type, bool Exchange, string Group)[] Kinds =
        {
            ("Currency", true, "Moneda"), ("Runes", true, "Runas"), ("SoulCores", true, "Soul Cores"), ("Essences", true, "Esencias"),
            ("UncutGems", true, "Gemas"), ("LineageSupportGems", true, "Gemas"),
            ("UniqueWeapons", false, "Únicos"), ("UniqueArmours", false, "Únicos"), ("UniqueAccessories", false, "Únicos"),
            ("UniqueFlasks", false, "Únicos"), ("UniqueJewels", false, "Únicos"), ("UniqueCharms", false, "Únicos"),
            ("UniqueSanctumRelics", false, "Únicos"), ("UniqueTablets", false, "Únicos"), ("PrecursorTablets", false, "Otros"),
            ("Verisium", true, "Otros"), ("Forgemarks", true, "Otros"),
            ("Fragments", true, "Otros"), ("Abyss", true, "Otros"), ("Idols", true, "Otros"), ("Ritual", true, "Otros"),
            ("Expedition", true, "Otros"), ("Delirium", true, "Otros"), ("Breach", true, "Otros"),
        };
        public static readonly string[] Groups = { "Moneda", "Runas", "Soul Cores", "Esencias", "Gemas", "Únicos", "Otros" };
        /// <summary>Lo que entra en la regla de moneda y runas valiosas del filtro.</summary>
        public static readonly string[] Valuable = { "Currency", "Runes", "SoulCores", "Essences", "Fragments", "Ritual", "Expedition", "Delirium", "Breach", "Abyss" };

        public static string[] TypesOf(string group) => Kinds.Where(k => group == null || k.Group == group).Select(k => k.Type).ToArray();
        public static bool IsUnique(string type) => type.StartsWith("Unique", StringComparison.Ordinal);

        internal class Table
        {
            public DateTime At;
            public bool Offline;
            public List<Price> List = new List<Price>();
            public Dictionary<string, Price> ByName = new Dictionary<string, Price>(StringComparer.OrdinalIgnoreCase);
        }

        readonly Func<string> league;
        readonly Func<bool> enabled;
        readonly Dictionary<string, Table> tables = new Dictionary<string, Table>();
        readonly Dictionary<string, Task> inflight = new Dictionary<string, Task>();
        readonly Dictionary<string, DateTime> failedAt = new Dictionary<string, DateTime>();
        readonly Dictionary<string, string> errors = new Dictionary<string, string>();
        readonly SemaphoreSlim gate = new SemaphoreSlim(2);

        /// <summary>Llegó (o falló) un tipo. Siempre en el hilo de la interfaz.</summary>
        public event Action Changed;
        public event Action<string> TableChanged;

        readonly Engine engine;
        public Prices(Func<string> league, Func<bool> enabled, Engine engine = null) { this.engine = engine; this.league = league; this.enabled = enabled; }

        public bool Enabled => enabled();
        string Key(string type) => league() + "|" + type;

        // ---------------------------------------------------------------- Formato

        static readonly NumberFormatInfo Es = new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

        public static string Num(double v) => v == 0 ? "0" : v < 0.1 ? v.ToString("0.00", Es) : v < 10 ? v.ToString("0.0", Es) : v.ToString("N0", Es);

        /// <summary>Menos de 1 divine: "3,4 ex". Desde 1 divine: "2,3 div (265 ex)".</summary>
        public static string Format(double ex, double exPerDiv) =>
            exPerDiv > 0 && ex >= exPerDiv ? Num(ex / exPerDiv) + " div (" + ex.ToString("N0", Es) + " ex)" : Num(ex) + " ex";

        public static string Percent(double v) => (v > 0 ? "+" : "") + Math.Round(v, 1).ToString("0.#", Es) + "%";

        // ---------------------------------------------------------------- Consulta

        /// <summary>Lo que ya está cargado, sin pedir nada.</summary>
        public Price Peek(string name, IEnumerable<string> types = null)
        {
            if (!Enabled || string.IsNullOrEmpty(name)) return null;
            foreach (var t in types ?? Kinds.Select(k => k.Type))
                if (tables.TryGetValue(Key(t), out var table) && table.ByName.TryGetValue(name, out var p)) return p;
            return null;
        }

        public IEnumerable<Price> All(IEnumerable<string> types) =>
            types.SelectMany(t => tables.TryGetValue(Key(t), out var table) ? table.List : new List<Price>());

        public bool Loaded(string type) => tables.ContainsKey(Key(type));
        public bool Loading(IEnumerable<string> types) => types.Any(t => inflight.ContainsKey(Key(t)));
        public string Error(IEnumerable<string> types) => types.Select(t => errors.TryGetValue(Key(t), out var e) ? e : null).FirstOrDefault(e => e != null);

        /// <summary>Hora más vieja de lo cargado, y si algo es de una copia vieja porque no hubo red.</summary>
        public DateTime? OldestAt(IEnumerable<string> types, out bool offline)
        {
            var found = types.Select(t => tables.TryGetValue(Key(t), out var table) ? table : null).Where(t => t != null).ToList();
            offline = found.Any(t => t.Offline);
            return found.Count == 0 ? (DateTime?)null : found.Min(t => t.At);
        }

        /// <summary>Busca por nombre; si no está cargado, pide los tipos que podrían tenerlo, de a uno, hasta encontrarlo.</summary>
        public async Task<Price> Find(string name, string itemClass = null, bool unique = false)
        {
            var p = Peek(name);
            if (p != null || !Enabled) return p;
            foreach (var t in Candidates(itemClass, unique))
            {
                await Ensure(t);
                p = Peek(name, new[] { t });
                if (p != null) return p;
            }
            return null;
        }

        /// <summary>Los tipos donde puede estar un item, según su clase en el juego.</summary>
        public static string[] Candidates(string itemClass, bool unique)
        {
            var c = (itemClass ?? "").ToLowerInvariant();
            if (unique)
            {
                if (c.Contains("tablet")) return new[] { "UniqueTablets" };
                if (c.Contains("relic")) return new[] { "UniqueSanctumRelics" };
                if (c.Contains("flask")) return new[] { "UniqueFlasks" };
                if (c.Contains("charm")) return new[] { "UniqueCharms" };
                if (c.Contains("jewel")) return new[] { "UniqueJewels" };
                if (c.Contains("amulet") || c.Contains("ring") || c.Contains("belt")) return new[] { "UniqueAccessories" };
                if (c.Contains("helmet") || c.Contains("glove") || c.Contains("boot") || c.Contains("armour") || c.Contains("shield") || c.Contains("buckler") || c.Contains("focus")) return new[] { "UniqueArmours" };
                return TypesOf("Únicos");
            }
            if (c.Contains("tablet")) return new[] { "PrecursorTablets" };
            if (c.Contains("socketable")) return new[] { "Runes", "SoulCores", "Idols" };
            if (c.Contains("gem")) return new[] { "UncutGems", "LineageSupportGems" };
            return Kinds.Where(k=>k.Exchange).Select(k=>k.Type).ToArray();
        }

        internal static string[] QuoteTypes(ItemText item)
        {
            string c = item.Class.ToLowerInvariant();
            if (item.Rarity == "Unique" || item.Rarity == "Relic") return Candidates(c,true);
            if (c.Contains("tablet")) return new[]{"PrecursorTablets"};
            if (c.Contains("gem") || item.Rarity == "Gem") return new[]{"UncutGems","LineageSupportGems"};
            if (c.Contains("socketable") || c.Contains("rune")) return new[]{"Runes","SoulCores","Idols","Abyss","Verisium"};
            if (c.Contains("verisium") || item.Name.Contains("Verisium")) return new[]{"Verisium","Currency"};
            if (item.Name.Contains("Forgemark") || item.Name.Contains("Bloodmark")) return new[]{"Forgemarks","Currency"};
            if (item.Name.Contains("Essence")) return new[]{"Essences","Currency"};
            if (item.Name.StartsWith("Omen of ")) return new[]{"Ritual"};
            if (item.Name.Contains("Catalyst")) return new[]{"Breach"};
            if (item.Name.Contains("Liquid ")) return new[]{"Delirium"};
            if (c.Contains("currency") || c.Contains("fragment") || c.Contains("stackable") || item.Rarity == "Currency" || item.Stack > 1)
                return Candidates(c,false);
            return Array.Empty<string>();
        }

        string lastFilterText;
        Node lastFilters;
        internal async Task<string> Lookup(string text, Func<bool> valid, IEnumerable<Compared> history, Action<double> observed=null, Action<SaleSignal> signal=null,Action<string> progress=null)
        {
            string T(string es,string en) => Lang.English ? en : es;
            if (!Enabled) return T("Precios desactivados","Prices disabled");
            var item = ItemText.Parse(text);
            var types = QuoteTypes(item);
            if (item.Name == "") return T("Objeto sin nombre","Missing item name");
            if (text.Replace("\r","").Split('\n').Contains("Unidentified") && (item.Rarity == "Unique" || item.Rarity == "Relic"))
                return T("Identificá el objeto para cotizarlo","Identify this item to check its price");
            var listing = System.Text.RegularExpressions.Regex.Match(text, @"(?im)^(?:Note: *)?~(?:b/o|price) +([0-9]+(?:[./][0-9]+)?) +([a-z0-9_-]+) *\r?$");
            bool uniqueGear=item.Rarity=="Unique" && (types.Contains("UniqueArmours") || types.Contains("UniqueWeapons") || types.Contains("UniqueAccessories")) && Icons.TradeBase(text,item.Rarity)!=null;
            if (types.Length == 0 || uniqueGear)
            {
                if (uniqueGear || item.Rarity=="Normal" || item.Rarity=="Magic" || item.Rarity=="Rare")
                {
                    _=Ensure("Currency");
                    Node details = null;
                    var basis=Icons.TradeBase(text,item.Rarity);
                    if (uniqueGear || item.Rarity=="Normal")
                    {
                        details=MarketQuote.Header(text,item.Class,item.Name);
                        if(basis==null && item.Rarity=="Normal")basis=item.Name;
                    }
                    else
                    {
                        if (text.Replace("\r","").Split('\n').Contains("Unidentified"))
                            return T("Identificá el objeto para comparar afijos","Identify item to compare modifiers");
                        details = text==lastFilterText && lastFilters!=null ? lastFilters :
                            await engine.Call("tradeFilters",new Dictionary<string,object>{{"text",text}});
                        if(valid()){lastFilterText=text;lastFilters=details;}
                        if (!valid()) return null;
                        if (details["item"]["base"].Text != "") basis=details["item"]["base"].Text;
                    }
                    if (basis!=null)
                    {
                        string selectedLeague=league();
                        var currencyTypes=new[]{"Currency"};

                        double? Rate(string coin)
                        {
                            var age=OldestAt(currencyTypes,out bool offline);
                            if(!age.HasValue || offline || DateTime.Now-age.Value>TimeSpan.FromHours(1)) return null;
                            var name=new ListingPrice{Coin=coin}.Name;
                            return Peek(name,currencyTypes)?.Ex;
                        }
                        var sample = await MarketQuote.Check(selectedLeague,basis,item.Rarity,()=>valid() && league()==selectedLeague,details,Rate,observed,null,signal,progress);
                        if (sample == null) return null;
                        var extra = listing.Success ? T("Precio publicado","Asking price")+"  ·  "+listing.Groups[1].Value+" "+listing.Groups[2].Value : ItemCard.Reference(text,history,selectedLeague);
                        return extra == null ? sample : sample+"\n"+extra;
                    }
                }
                if (listing.Success) return T("Precio publicado","Asking price")+"  ·  "+listing.Groups[1].Value+" "+listing.Groups[2].Value;
                return ItemCard.Reference(text,history,league()) ?? T("Sin cotización disponible","No quote available");
            }
            var names = new List<string> { item.Name };
            if (item.Name.StartsWith("Uncut "))
            {
                var level = System.Text.RegularExpressions.Regex.Match(text, @"(?m)^(?:Gem )?Level: *([0-9]+)");
                if (level.Success) names.Insert(0,item.Name+" (Level "+level.Groups[1].Value+")");
            }
            string unavailable = T("No se pudo consultar el precio","Price lookup failed");
            string lg = league();
            var deadline = Task.Delay(10000);
            foreach (var type in types.OrderByDescending(k=>names.Any(n=>Peek(n,new[]{k})!=null)))
            {
                if (!valid() || league()!=lg) return null;
                var request = Ensure(type);
                if (await Task.WhenAny(request,deadline) != request) return unavailable;
                await request;
                if (!valid() || league()!=lg) return null;
                foreach (var name in names)
                {
                    var p = Peek(name,new[]{type});
                    if (p == null || p.Ex <= 0) continue;
                    OldestAt(new[]{type},out bool stale);
                    string amount = Lang.English ? p.Text.Replace("desde ","from ") : p.Text;
                    string source = stale ? T("En caché","Cached") : "poe.ninja";
                    return source+"  ·  "+lg+"  ≈  "+amount+(item.Stack>1 ? "  ×  "+item.Stack+"  ≈  "+p.Times(item.Stack) : "");
                }
            }
            OldestAt(types,out bool offline);
            return Error(types)!=null || offline ? unavailable : T("Sin cotización en poe.ninja","No quote on poe.ninja");
        }

        // ---------------------------------------------------------------- Pedidos

        public Task Ensure(IEnumerable<string> types, bool force = false) => Task.WhenAll(types.ToList().Select(t => Ensure(t, force)));

        public Task Ensure(string type, bool force = false)
        {
            if (!Enabled) return Task.CompletedTask;
            var key = Key(type);
            if (inflight.TryGetValue(key, out var running)) return running;
            if (!force)
            {
                if (tables.TryGetValue(key, out var t) && DateTime.Now - t.At < Fresh) return Task.CompletedTask;
                if (failedAt.TryGetValue(key, out var when) && DateTime.Now - when < Retry) return Task.CompletedTask;
            }
            var task = Load(type, key, force);
            if (!task.IsCompleted) inflight[key] = task;
            return task;
        }

        async Task Load(string type, string key, bool force)
        {
            var lg = league();
            var exchange = Kinds.First(k => k.Type == type).Exchange;
            Table table = null; string error = null;
            await gate.WaitAsync();
            try { table = await Task.Run(() => Fetch(lg, type, exchange, force)); }
            catch (Exception e) { error = e is WebException ? "No pudimos bajar los precios." : e.Message; Log.Write("precios " + type + ": " + e.Message); }
            finally { gate.Release(); }
            inflight.Remove(key);
            if (table != null) { tables[key] = table; errors.Remove(key); failedAt.Remove(key); }
            else { errors[key] = error ?? "No pudimos bajar los precios."; failedAt[key] = DateTime.Now; }
            if(key==Key(type)) { TableChanged?.Invoke(type); Changed?.Invoke(); }
        }

        static string FileOf(string lg, string type) => Path.Combine(Dir, new string((lg + "-" + type).Select(c => char.IsLetterOrDigit(c) && c < 128 || c == '-' ? c : '_').ToArray()) + ".json");

        // Corre fuera del hilo de la interfaz.
        static Table Fetch(string lg, string type, bool exchange, bool force)
        {
            var file = FileOf(lg, type);
            Table cached = null;
            try { if (File.Exists(file)) cached = Read(file); } catch (Exception e) { Log.Write("precios: caché ilegible: " + e.Message); }
            if (!force && cached != null && DateTime.Now - cached.At < Fresh) return cached;
            try
            {
                var url = Host + (exchange ? "exchange/current/overview" : "stash/current/item/overview") + "?league=" + Uri.EscapeDataString(lg) + "&type=" + type;
                var table = Parse(Download(url), exchange, type);
                Directory.CreateDirectory(Dir);
                Write(file, table);
                table.At = DateTime.Now;
                return table;
            }
            catch (Exception e) when (e is WebException || e is IOException || e is InvalidDataException || e is ArgumentException || e is InvalidOperationException)
            {
                if (cached == null) throw;
                Log.Write("precios " + type + ": se usa la copia vieja (" + e.Message + ")");
                cached.Offline = true;
                return cached;
            }
        }

        static string Download(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "PobOverlay"; req.Accept = "application/json"; req.AllowAutoRedirect = false;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Timeout = req.ReadWriteTimeout = 10000;
            using (var r = (HttpWebResponse)req.GetResponse())
            using (var s = r.GetResponseStream())
            using (var mem = new MemoryStream())
            {
                if (r.StatusCode != HttpStatusCode.OK) throw new InvalidDataException("HTTP " + (int)r.StatusCode);
                var buf = new byte[16384];
                for (int n; (n = s.Read(buf, 0, buf.Length)) > 0;)
                {
                    mem.Write(buf, 0, n);
                    if (mem.Length > MaxBytes) throw new InvalidDataException("respuesta demasiado grande");
                }
                return System.Text.Encoding.UTF8.GetString(mem.ToArray());
            }
        }

        /// <summary>Convierte la respuesta de poe.ninja. El valor viene en la moneda principal; se pasa a exaltados.</summary>
        internal static Table Parse(string json, bool exchange, string type)
        {
            var root = Json.Read(json);
            var core = root["core"];
            var rates = core["rates"];
            string primary = core["primary"].Text;
            double? exRate = rates["exalted"].Number;
            double mult = primary == "exalted" ? 1 : exRate ?? 0;
            // Cuántos exaltados vale un divine.
            double perDiv = primary == "divine" ? exRate ?? 0 : (rates["divine"].Number > 0 ? 1 / rates["divine"].Number.Value : 0);
            var table = new Table { At = DateTime.Now };
            var names = new Dictionary<string, string>();
            if (exchange)
            {
                foreach (var i in root["items"]) names[i["id"].Text] = i["name"].Text;
                if (perDiv <= 0 && primary == "exalted")
                    foreach (var l in root["lines"]) if (l["id"].Text == "divine" && l["primaryValue"].Number > 0) perDiv = l["primaryValue"].Number.Value;
            }
            if (mult <= 0) return table;
            if (exchange)
            {
                foreach (var l in root["lines"])
                {
                    var v = l["primaryValue"].Number;
                    if (v == null || v <= 0 || !names.TryGetValue(l["id"].Text, out var name) || name == "") continue;
                    var p = new Price { Name = name, Type = type, Ex = v.Value * mult, ExPerDiv = perDiv, Week = l["sparkline"]["totalChange"].Number };
                    if (!table.ByName.ContainsKey(name)) { table.ByName[name] = p; table.List.Add(p); }
                }
            }
            else
            {
                // Variantes con el mismo nombre: el más barato que no esté corrupto (si todos lo están, el más barato) y se marca "desde".
                foreach (var g in root["lines"].Where(l => l["name"].Text != "" && l["primaryValue"].Number > 0).GroupBy(l => l["name"].Text, StringComparer.OrdinalIgnoreCase))
                {
                    var all = g.ToList();
                    var pool = all.Where(l => !l["corrupted"].True).ToList();
                    var best = (pool.Count > 0 ? pool : all).OrderBy(l => l["primaryValue"].Number).First();
                    var p = new Price
                    {
                        Name = g.Key, Type = type, Base = best["baseType"].Text, Ex = best["primaryValue"].Number.Value * mult, ExPerDiv = perDiv,
                        Week = (best["sparkLine"]["totalChange"].Number), From = all.Count > 1,
                    };
                    table.ByName[p.Name] = p; table.List.Add(p);
                }
            }
            return table;
        }

        static Table Read(string file)
        {
            var j = Json.Read(File.ReadAllText(file));
            var t = new Table { At = File.GetLastWriteTime(file) };
            double perDiv = j["perDiv"].Number ?? 0;
            foreach (var i in j["items"])
            {
                var p = new Price { Name = i["n"].Text, Type = i["t"].Text, Base = i["b"].Text, Ex = i["e"].Number ?? 0, ExPerDiv = perDiv, Week = i["w"].Number, From = i["f"].True };
                if (p.Name != "" && !t.ByName.ContainsKey(p.Name)) { t.ByName[p.Name] = p; t.List.Add(p); }
            }
            return t;
        }

        static void Write(string file, Table t)
        {
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, Json.Write(new
            {
                perDiv = t.List.Count > 0 ? t.List[0].ExPerDiv : 0,
                items = t.List.Select(p => new { n = p.Name, t = p.Type, b = p.Base, e = p.Ex, w = p.Week, f = p.From }).ToList(),
            }));
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
        }
    }
}
