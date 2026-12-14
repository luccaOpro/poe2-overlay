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
            p.Children.Add(Ui.Text("Mientras jugás con el panel cerrado. Usa el último personaje importado en PoB y conserva tus favoritos.", "Soft", 12));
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
            var shortcuts = new WrapPanel();
            p.Children.Add(shortcuts);
            foreach (var item in DockWindow.Pages)
            {
                shortcuts.Children.Add(Ui.Chip(item.Page, Settings.Shortcuts.Contains(item.Page), () =>
                {
                    if (!Settings.Shortcuts.Remove(item.Page)) Settings.Shortcuts.Add(item.Page);
                    Settings.Save();
                    dock.SetShortcuts(Settings.Shortcuts);
                    Arrange();
                    panel.Redraw();
                }));
            }
            return Ui.Card(p);
        }
    }
}
