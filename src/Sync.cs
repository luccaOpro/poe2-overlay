using System.Linq;
using System;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    partial class App
    {
        readonly SyncSchedule sync = new SyncSchedule();
        bool hiddenImport;
        public string ConnectionLabel => Importing ? (hiddenImport ? "PoB en segundo plano" : "Sincronizando…")
            : sync.LoginRequired ? "PoB · Revisá el acceso"
            : Pob == PobLink.State.Connected ? "PoB conectado"
            : Pob == PobLink.State.Separate ? "PoB sin enlace"
            : Pob == PobLink.State.Closed ? "PoB cerrado" : "PoB · Sin verificar";
        public string ConnectionColor => sync.LoginRequired ? "Bad" :
            Importing || Pob == PobLink.State.Connected ? "Good" : "Soft";
        public string ConnectionTip => sync.LoginRequired ? "Importá el personaje en PoB y pulsá Actualizar."
            : Pob == PobLink.State.Connected && !hiddenImport ? "El enlace de Path of Building está activo."
            : "Al actualizar, el overlay puede iniciar una instancia temporal de PoB sin cerrar tu ventana.";

        void CheckSync()
        {
            if (!sync.Ready(DateTime.UtcNow, Settings.SyncMinutes,
                State != null && Settings.Source == "" && !Quitting && !panel.IsVisible,
                Importing || loadGate.CurrentCount == 0 || reloadSoon.IsEnabled)) return;
            if (Native.IsGame(Native.ForegroundProcess())) StartImport(true);
        }

        public FrameworkElement SyncSettings()
        {
            var p = new StackPanel();
            p.Children.Add(Ui.Title("Actualizar personaje", "Text"));
            var times = new WrapPanel();
            foreach (int minutes in new[] { 0, 5, 10, 20 })
                times.Children.Add(Ui.Chip(minutes == 0 ? "Manual" : minutes + " min", Settings.SyncMinutes == minutes, () =>
                {
                    Settings.SyncMinutes = minutes;
                    sync.Schedule(DateTime.UtcNow, minutes, login: sync.LoginRequired);
                    Settings.Save();
                    panel.Redraw();
                }));
            p.Children.Add(times);
            p.Children.Add(Ui.Rule());
            p.Children.Add(Ui.Title("Accesos de la barra lateral", "Text"));
            p.Children.Add(Ui.Text("Elegí qué accesos aparecen en la barra flotante del juego.", "Soft", 12));
            var shortcuts = new WrapPanel { Margin = new Thickness(0,7,0,3) };
            p.Children.Add(shortcuts);
            foreach (var item in DockWindow.Pages)
            {
                var shortcut = Ui.Chip("", Settings.Shortcuts.Contains(item.Page), () =>
                {
                    if (!Settings.Shortcuts.Remove(item.Page)) Settings.Shortcuts.Add(item.Page);
                    Settings.Save();
                    dock?.SetShortcuts(Settings.Shortcuts);
                    Arrange();
                    panel.Redraw();
                });
                shortcut.FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets");
                shortcut.Content = item.Icon;
                shortcut.FontSize = 16;
                shortcut.Padding = new Thickness(7);
                shortcut.ToolTip = Lang.T(item.Page);
                ToolTipService.SetInitialShowDelay(shortcut, 80);
                shortcuts.Children.Add(shortcut);
            }
            var names = DockWindow.Pages.Where(x => Settings.Shortcuts.Contains(x.Page)).Select(x => Lang.T(x.Page)).ToArray();
            p.Children.Add(Ui.Text(names.Length == 0 ? "Sin accesos" : string.Join("   ·   ", names), "Gold", 12));
            return p;
        }
    }
}
