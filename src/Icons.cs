using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PobOverlay
{
    /// <summary>
    /// Dibujos de items y habilidades, de RePoE. Cada uno se baja una sola vez a la carpeta del usuario, solo si se muestra.
    /// El pedido no lleva ningún dato del jugador. Si algo falla, la vista queda sin dibujo y no se reintenta hasta reiniciar.
    /// </summary>
    static class Icons
    {
        const string Host = "https://repoe-fork.github.io/poe2/Art/";
        const int MaxBytes = 1 << 20, MaxCached = 300;
        static readonly string Dir = Path.Combine(Settings.Folder, "icons");
        static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        /// <summary>Ajuste del jugador. Apagado: no se pide nada a la red y no se devuelve nada.</summary>
        public static bool On = true;
        /// <summary>Escala de la pantalla donde se dibuja, para decodificar a la medida.</summary>
        public static double Scale = 1;

        // Todo se usa desde el hilo de la interfaz, salvo la descarga en sí.
        static Dictionary<string, string> items, uniques, gems, others;
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();
        static readonly Queue<string> order = new Queue<string>();
        static readonly Dictionary<string, List<(Image Target, int Px)>> waiting = new Dictionary<string, List<(Image, int)>>();
        static readonly HashSet<string> failed = new HashSet<string>();
        static readonly SemaphoreSlim slots = new SemaphoreSlim(3);

        /// <summary>Hay descargas en curso (para las capturas de desarrollo).</summary>
        public static bool Busy => waiting.Count > 0;

        static void Load()
        {
            if (items != null) return;
            items = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            uniques = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            gems = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            others = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icons.tsv"))
            using (var r = new StreamReader(s))
                for (string line; (line = r.ReadLine()) != null;)
                {
                    var p = line.Split('\t');
                    if (p.Length != 3) continue;
                    var map = p[0] == "item" ? items : p[0] == "unique" ? uniques : p[0] == "gem" ? gems : p[0] == "other" ? others : null;
                    if (map != null) map[p[1]] = p[2];
                }
        }

        /// <summary>El dibujo de un item. Únicos por su nombre; el resto, o si no hay, por su base. Sin dibujo conocido: null.</summary>
        public static FrameworkElement Item(string title, string baseName, string rarity, double size)
        {
            if (!On) return null;
            Load();
            string route = null;
            if ((rarity == "UNIQUE" || rarity == "RELIC") && !string.IsNullOrEmpty(title)) uniques.TryGetValue(title, out route);
            if (route == null && !string.IsNullOrEmpty(baseName))
            {
                // "Runemastered Ironhead Spear": si la tabla no trae el nombre entero, sin la primera palabra.
                if (!items.TryGetValue(baseName, out route) && baseName.IndexOf(' ') > 0) items.TryGetValue(baseName.Substring(baseName.IndexOf(' ') + 1), out route);
            }
            return route == null ? null : Box(route, size);
        }

        /// <summary>El juego conoce esta base (está en la tabla de items). Para no escribir en un filtro un nombre que lo haría rechazar.</summary>
        public static bool KnownBase(string name) { Load(); return items.ContainsKey(name); }

        // El borde recibe el mouse incluso cuando el dibujo no es interactivo.
        public static FrameworkElement GemLabel(string name, string label, double size)
        {
            var picture = Gem(name, size) as Border;
            if (picture?.Child is Image image && image.Source != null)
            {
                picture.IsHitTestVisible = true;
                picture.Background = Brushes.Transparent;
                picture.ToolTip = label;
                System.Windows.Automation.AutomationProperties.SetName(picture, label);
                return picture;
            }
            return Ui.Text(label, "Soft", 12);
        }

        public static FrameworkElement Gem(string name, double size)
        {
            if (!On) return null;
            Load();
            if (name == "Tamed Companion" || name?.StartsWith("Companion: ", StringComparison.Ordinal) == true)
                name = "Companion: {0}";
            if (string.IsNullOrEmpty(name) || !gems.TryGetValue(name, out var route)) return null;
            return new Border { Background = Art.Paint("skillpanelskilliconframe"), Padding = new Thickness(1), Child = Box(route, size - 2) };
        }

        /// <summary>El dibujo de algo con precio: único, moneda, runa, gema... "Uncut Skill Gem (Level 12)" usa el de la gema sin nivel.</summary>
        public static FrameworkElement Priced(Price p, double size)
        {
            if (Prices.IsUnique(p.Type)) return Item(p.Name, p.Base, "UNIQUE", size);
            if (!On) return null;
            Load();
            int level = p.Name.IndexOf(" (Level ", StringComparison.Ordinal);
            foreach (var name in level > 0 ? new[] { p.Name, p.Name.Substring(0, level) } : new[] { p.Name })
                foreach (var map in new[] { others, items, gems })
                    if (map.TryGetValue(name, out var route)) return Box(route, size);
            return null;
        }

        /// <summary>Contenedor de tamaño fijo y transparente: nada salta cuando llega la imagen.</summary>
        static FrameworkElement Box(string route, double size)
        {
            var img = new Image { Stretch = Stretch.Uniform, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Fill(img, route, (int)Math.Round(size * Scale));
            return new Border { Width = size, Height = size, Child = img, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        }

        static string FileOf(string route) => Path.Combine(Dir, new string(route.Select(c => char.IsLetterOrDigit(c) && c < 128 ? c : '_').ToArray()) + ".png");

        static void Fill(Image target, string route, int px)
        {
            var key = route + "@" + px;
            if (cache.TryGetValue(key, out var src)) { target.Source = src; return; }
            var file = FileOf(route);
            if (File.Exists(file)) { Decode(target, route, key, file, px); return; }
            if (failed.Contains(route)) return;
            if (!waiting.TryGetValue(route, out var list)) { waiting[route] = list = new List<(Image, int)>(); Download(route, file); }
            list.Add((target, px));
        }

        static async void Download(string route, string file)
        {
            bool ok = false;
            await slots.WaitAsync();
            try { ok = await Task.Run(() => Fetch(route, file)); }
            catch (Exception e) { Log.Write("icono: " + e.Message); }
            finally { slots.Release(); }
            var list = waiting[route];
            waiting.Remove(route);
            if (!ok) { failed.Add(route); return; }
            foreach (var w in list) Decode(w.Target, route, route + "@" + w.Px, file, w.Px);
        }

        static void Decode(Image target, string route, string key, string file, int px)
        {
            try
            {
                var b = new BitmapImage();
                using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    b.BeginInit();
                    b.DecodePixelHeight = Math.Max(1, px);
                    b.CacheOption = BitmapCacheOption.OnLoad;
                    b.StreamSource = f;
                    b.EndInit();
                }
                b.Freeze();
                cache[key] = b;
                order.Enqueue(key);
                while (order.Count > MaxCached) cache.Remove(order.Dequeue());
                target.Source = b;
            }
            catch (Exception e)
            {
                Log.Write("icono: " + e.Message);
                failed.Add(route);
                try { File.Delete(file); } catch (IOException) { }
            }
        }

        static bool Fetch(string route, string file)
        {
            var tmp = file + ".tmp";
            try
            {
                Directory.CreateDirectory(Dir);
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(new Uri(Host + route + ".png"));
                req.Timeout = req.ReadWriteTimeout = 10000;
                req.UserAgent = "PobOverlay";
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var body = resp.GetResponseStream())
                using (var mem = new MemoryStream())
                {
                    if (resp.ContentLength > MaxBytes) return false;
                    var buf = new byte[8192];
                    for (int n; (n = body.Read(buf, 0, buf.Length)) > 0;)
                    {
                        mem.Write(buf, 0, n);
                        if (mem.Length > MaxBytes) return false;
                    }
                    var data = mem.ToArray();
                    if (data.Length < Png.Length || !data.Take(Png.Length).SequenceEqual(Png)) return false;
                    File.WriteAllBytes(tmp, data);
                }
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
                return true;
            }
            catch (Exception e) when (e is WebException || e is IOException || e is UnauthorizedAccessException || e is NotSupportedException)
            {
                Log.Write("icono " + route + ": " + e.Message);
                try { File.Delete(tmp); } catch (IOException) { }
                return false;
            }
        }
    }
}
