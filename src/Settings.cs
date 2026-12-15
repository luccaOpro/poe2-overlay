using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PobOverlay
{
    public class Settings
    {
        public bool LiveXp {get;set;}
        public bool TrackMaps {get;set;} = true;
        public bool MapAlerts {get;set;} = true;
        public Dictionary<string,string> StashLibrary {get;set;} = new Dictionary<string,string>();
        public string StashPattern {get;set;} = "";
        public Dictionary<string,string[]> MapRulesByBuild {get;set;} = new Dictionary<string,string[]>();
        public string Language { get; set; } = "es";
        public bool Reenter { get; set; } = true;
        public string TabOrder { get; set; } = "";
        public string Theme { get; set; } = "dark";
        public int SyncMinutes { get; set; } = 10;
        public List<string> Shortcuts { get; set; } = new List<string> { "Personaje", "Tienda" };
        public string PanelKey { get; set; } = "Alt+B";
        public bool CompactCompare { get; set; }
        public bool CompactPanel { get; set; }
        /// <summary>Vacío: el personaje importado en PoB. Si no, la ruta de una build guardada.</summary>
        public string Source { get; set; } = "";
        /// <summary>Habilidad elegida para medir el daño, por personaje.</summary>
        public Dictionary<string, string> MainSkills { get; set; } = new Dictionary<string, string>();
        /// <summary>Vacío: la liga del personaje.</summary>
        public string TradeLeague { get; set; } = "";
        public string PobFolder { get; set; } = "";
        public double? PanelLeft { get; set; }
        public double? PanelTop { get; set; }
        /// <summary>Opacidad del fondo de las ventanas, de 50 a 100. El texto siempre es opaco.</summary>
        public int Opacity { get; set; } = 84;
        public string DockSide { get; set; } = "right";
        /// <summary>Altura de la solapa sobre el borde: fracción del recorrido, de 0 (arriba) a 1 (abajo).</summary>
        public double DockAt { get; set; } = 0.5;
        /// <summary>Habilidades elegidas para sumar el daño, por personaje.</summary>
        public Dictionary<string, List<string>> FullDpsSkills { get; set; } = new Dictionary<string, List<string>>();
        /// <summary>Acto elegido a mano para la penalidad de resistencias, por personaje. Sin entrada: automático.</summary>
        public Dictionary<string, int> Acts { get; set; } = new Dictionary<string, int>();
        /// <summary>Pesos de la búsqueda de mejoras (estadística de PoB a peso de 0 a 1), por personaje. Sin entrada: daño y vida efectiva.</summary>
        public Dictionary<string, Dictionary<string, double>> TradeWeights { get; set; } = new Dictionary<string, Dictionary<string, double>>();
        /// <summary>Dibujos de items y habilidades, bajados de RePoE.</summary>
        public bool Icons { get; set; } = true;
        /// <summary>Precios de poe.ninja: la pestaña y los pedidos de red.</summary>
        public bool Prices { get; set; } = true;
        // Filtro de loot: la base (ruta, "none" o vacío para el más nuevo) y qué reglas se suman.
        public string FilterBase { get; set; } = "";
        public bool FilterBases { get; set; } = true;
        public bool FilterUniques { get; set; } = true;
        public bool FilterValuable { get; set; } = true;
        public double FilterMin { get; set; } = 10;
        public string GuideFile { get; set; } = "";
        /// <summary>Última versión cuyas novedades ya se leyeron.</summary>
        public string NewsSeen { get; set; } = "";
        // Últimos valores usados en la tienda.
        public string TradeStatus { get; set; } = "securable";
        public string TradeCurrency { get; set; } = "";
        public string TradePriceMin { get; set; } = "";
        public string TradePriceMax { get; set; } = "";
        public int TradePreset { get; set; } = 80;

        // En la carpeta del usuario, para que no dependa de dónde esté el programa.
        static string ProfilePath() { var path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return string.IsNullOrEmpty(path) ? Environment.GetEnvironmentVariable("USERPROFILE") : path; }
        public static readonly string Folder = Path.Combine(ProfilePath(), ".pob-overlay");
        static string File_ => Path.Combine(Folder, "settings.json");

        public static Settings Load()
        {
            try { return Fixed(Json.Read<Settings>(File.ReadAllText(File_)) ?? new Settings()); }
            catch (Exception) { return new Settings(); }
        }

        static Settings Fixed(Settings s)
        {
            s.FullDpsSkills = s.FullDpsSkills ?? new Dictionary<string, List<string>>();
            s.StashLibrary = s.StashLibrary ?? new Dictionary<string,string>();
            s.MapRulesByBuild = s.MapRulesByBuild ?? new Dictionary<string,string[]>();
            s.Acts = s.Acts ?? new Dictionary<string, int>();
            s.TradeWeights = s.TradeWeights ?? new Dictionary<string, Dictionary<string, double>>();
            s.SyncMinutes = SyncSchedule.Interval(s.SyncMinutes);
            if (s.Shortcuts == null) s.Shortcuts = new List<string> { "Personaje", "Tienda" };
            s.Opacity = Math.Max(50, Math.Min(100, s.Opacity));
            if (s.DockSide != "left") s.DockSide = "right";
            s.DockAt = DockMath.Clamp(s.DockAt);
            return s;
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            var tmp = File_ + ".tmp";
            File.WriteAllText(tmp, Json.Write(new { LiveXp, TrackMaps, MapAlerts, StashLibrary, StashPattern, MapRulesByBuild, Language, Reenter, TabOrder, Theme, SyncMinutes, Shortcuts, PanelKey, CompactCompare, CompactPanel, Source, MainSkills, TradeLeague, PobFolder, PanelLeft, PanelTop, Opacity, DockSide, DockAt, FullDpsSkills, Acts, TradeWeights, Icons, Prices, FilterBase, FilterBases, FilterUniques, FilterValuable, FilterMin, GuideFile, NewsSeen, TradeStatus, TradeCurrency, TradePriceMin, TradePriceMax, TradePreset }));
            if (File.Exists(File_)) File.Replace(tmp, File_, null); else File.Move(tmp, File_);
        }


        public string FindPob()
        {
            if (PobFolder != "" && File.Exists(Path.Combine(PobFolder, "lua51.dll"))) return PobFolder;
            var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Path of Building Community (PoE2)");
            return File.Exists(Path.Combine(d, "lua51.dll")) ? d : null;
        }

        public static string BuildsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Path of Building (PoE2)", "Builds");

        public static FileInfo[] Builds()
        {
            var d = new DirectoryInfo(BuildsFolder);
            return d.Exists ? d.GetFiles("*.xml", SearchOption.AllDirectories).OrderByDescending(f => f.LastWriteTime).ToArray() : new FileInfo[0];
        }

        public const string ImportFile = "poe_api_response.json";
        static string LastCharacter => Path.Combine(Folder, "character.json");

        /// <summary>
        /// PoB deja en un archivo la última respuesta de GGG. A veces es la lista de personajes y no un personaje:
        /// por eso guardamos una copia del último que sirvió.
        /// </summary>
        public string ReadCharacter(out DateTime when)
        {
            var pob = FindPob();
            var source = pob == null ? null : Path.Combine(pob, ImportFile);
            try
            {
                if (source != null && File.Exists(source) &&
                    (!File.Exists(LastCharacter) || File.GetLastWriteTime(source) > File.GetLastWriteTime(LastCharacter)))
                {
                    string text;
                    using (var f = new StreamReader(new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) text = f.ReadToEnd();
                    var c = Json.Read(text)["character"];
                    if (c["equipment"].Exists && c["passives"].Exists)
                    {
                        when = File.GetLastWriteTime(source);
                        CacheCharacter(text, when);
                        return text;
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is InvalidOperationException) { Log.Write("personaje: " + e.Message); }
            when = DateTime.MinValue;
            if (!File.Exists(LastCharacter)) return null;
            when = File.GetLastWriteTime(LastCharacter);
            return File.ReadAllText(LastCharacter);
        }

        public void CacheCharacter(string text, DateTime when)
        {
            Directory.CreateDirectory(Folder);
            var tmp = LastCharacter + ".tmp";
            File.WriteAllText(tmp, text);
            File.SetLastWriteTime(tmp, when);
            if (File.Exists(LastCharacter)) File.Replace(tmp, LastCharacter, null); else File.Move(tmp, LastCharacter);
            File.SetLastWriteTime(LastCharacter, when);
        }
    }
}
