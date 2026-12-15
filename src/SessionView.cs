using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PobOverlay
{
    partial class App
    {
        internal readonly PlaySession Session=new PlaySession();
        readonly ZoneLog zoneLog=new ZoneLog();
        readonly DispatcherTimer playTimer=new DispatcherTimer(DispatcherPriority.Background){ Interval=TimeSpan.FromSeconds(1) };
        string clientLog;
        internal bool LogFound => clientLog != null;
        DateTime lastPoll,findAfter;
        bool polling;
        internal string RuleKey=>Settings.Source!="" ? Settings.Source : owner!="" ? owner : "default";
        internal string[] Rules()
        {
            if(Settings.MapRulesByBuild.TryGetValue(RuleKey,out var saved) && saved!=null && saved.Length==3) return (string[])saved.Clone();
            return new[]{MapRules.Dangerous,MapRules.Warn,MapRules.Worth};
        }

        static string FindLog()
        {
            foreach(var process in System.Diagnostics.Process.GetProcesses())
            using(process)
            {
                try
                {
                    if(!Native.IsGame(process.ProcessName)) continue;
                    var file=Path.Combine(Path.GetDirectoryName(process.MainModule.FileName),"logs","Client.txt");
                    if(File.Exists(file)) return file;
                }
                catch(Exception) { }
            }
            return null;
        }

        async void PollSession(object sender,EventArgs e)
        {
            if(polling || Quitting || !Settings.TrackMaps || !front) {lastPoll=DateTime.UtcNow;return;}
            var now=DateTime.UtcNow;
            bool game=Native.IsGame(Native.ForegroundProcess());
            double elapsed=(now-lastPoll).TotalSeconds;
            lastPoll=now;
            if(!game) return;
            polling=true;
            try
            {
                if(clientLog==null && now>=findAfter)
                {
                    findAfter=now.AddSeconds(30);
                    clientLog=await Task.Run(FindLog);
                }
                if(clientLog==null) { UpdateSession(); return; }
                var events=await Task.Run(()=>zoneLog.Read(clientLog));
                if(Quitting || !Settings.TrackMaps) return;
                Session.Tick(elapsed,true);
                foreach(var line in events) Session.Enter(line);
                UpdateSession();
            }
            catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) { clientLog=null; }
            finally { polling=false; }
        }
        internal void UpdateSession()
        {
            if(dock!=null && dock.ShowClock(Settings.TrackMaps && Session.InMap ? PlaySession.Clock(Session.Current) : null)) Arrange();
            panel?.UpdateSession();
        }
    }

    partial class PanelWindow
    {
        bool stashOpen,ruleEditor;
        TextBlock liveClock,liveTotal,liveAverage,liveMaps,liveName,liveXp,liveDelta,liveHistory;
        string previousHistory;
        static TextBlock Meter(StackPanel host,string label,string color)
        {
            var p=new StackPanel{Margin=new Thickness(4,6,4,8)};
            p.Children.Add(Ui.Text(label,"Soft",12));
            var value=Ui.Text("–",color,23);
            value.FontFamily=Ui.Heading;
            value.Margin=new Thickness(0,4,0,0);
            p.Children.Add(value);host.Children.Add(p);
            return value;
        }
        void DrawSession()
        {
            var session=new StackPanel();
            liveName=Ui.Title("","Gold");liveName.VerticalAlignment=VerticalAlignment.Center;
            var reset=Ui.Icon("\uE72C",Local("Reiniciar sesión","Reset session"),()=>{
                app.Session.Reset();app.UpdateSession();UpdateSession();
            });
            session.Children.Add(Ui.Row(liveName,reset));
            var timers=new StackPanel{Orientation=Orientation.Horizontal};
            liveClock=Meter(timers,Local("Mapa","Map"),"Gold");
            liveAverage=Meter(timers,Local("Promedio","Average"),"Text");
            liveTotal=Meter(timers,Local("En mapas","In maps"),"Text");
            liveMaps=Meter(timers,Local("Mapas","Maps"),"Text");
            foreach(StackPanel p in timers.Children) p.Width=111;
            session.Children.Add(timers);
            session.Children.Add(Ui.Rule(7));
            var xp=new StackPanel{Orientation=Orientation.Horizontal};
            liveDelta=Meter(xp,Local("Experiencia","Experience"),"Text");
            liveXp=Meter(xp,"XP/h","Good");
            foreach(StackPanel p in xp.Children) p.Width=216;
            session.Children.Add(xp);
            session.Children.Add(Ui.Text(app.Settings.Source!="" ? Local("XP disponible con el personaje importado.","XP requires an imported character.") :
                Local("XP entre importaciones separadas por al menos un minuto.","XP between imports at least one minute apart."),"Soft",12));
            body.Children.Add(Ui.Card(session,10,12));
            body.Children.Add(Ui.Title(Local("Últimos mapas","Recent maps"),"Gold"));
            liveHistory=Ui.Text("","Text",14);liveHistory.LineHeight=25;
            previousHistory=null;
            body.Children.Add(liveHistory);
            UpdateSession();
        }
        static string Local(string es,string en)=>Lang.English?en:es;
        internal void UpdateSession()
        {
            if(liveClock==null || tab!="Sesión") return;
            var s=app.Session;
            liveName.Text=!app.Settings.TrackMaps ? Local("Cronómetro desactivado","Timer disabled") :
                !app.LogFound && s.Maps==0 ? Local("Esperando el registro del juego","Waiting for game log") :
                s.InMap ? Local("Mapa en curso","In map") : s.Maps>0 ? Local("Último mapa","Last map") : Local("Esperando el primer mapa","Waiting for the first map");
            liveClock.Text=PlaySession.Clock(s.Current);
            liveAverage.Text=PlaySession.Clock(s.Average);
            liveTotal.Text=PlaySession.Clock(s.Total);
            liveMaps.Text=s.Maps.ToString();
            liveXp.Text=s.Hourly.HasValue ? s.Hourly.Value.ToString("N0") : "–";
            liveDelta.Text=s.Hourly.HasValue ? s.Gain.ToString("+#,0;-#,0;0") : "–";
            string history=string.Join("\n",s.Recent.Select(m=>PlaySession.Clock(m.seconds)+"     "+m.name));
            if(history!=previousHistory)
            {
                previousHistory=history;
                liveHistory.Text=history!=""?history:Local("Al entrar a un mapa vas a ver su duración acá.","Enter a map to see its duration here.");
            }
        }

        void StashTools()
        {
            var box=new StackPanel();
            var toggle=Ui.Button(Local("Buscar en el alijo","Stash search")+(stashOpen?"  −":"  +"),()=>{stashOpen=!stashOpen;Draw();},true);
            toggle.HorizontalContentAlignment=HorizontalAlignment.Left;
            box.Children.Add(toggle);
            if(stashOpen)
            {
                box.Children.Add(Ui.Rule(7));
                box.Children.Add(Ui.Text(Local("Copiá un patrón y pegalo en la búsqueda del alijo.","Copy a pattern and paste it into stash search."),"Soft",12));
                var query=Ui.Box(app.Settings.StashPattern);
                var note=Ui.Text("","Gold",12);
                var choices=new WrapPanel();
                void Add(string es,string en,string pattern)
                {
                    var b=Ui.Chip(Local(es,en),false,()=>query.Text=pattern);
                    b.ToolTip=pattern;
                    choices.Children.Add(b);
                }
                Add("Vida","Life","maximum life");
                Add("Resistencias","Resists","resistance");
                Add("Esbirros","Minions","minion");
                Add("Mapas","Maps","waystone");
                Add("Bases","Bases","heavy belt|gold ring|stellar amulet");
                Add("Velocidad","Speed","movement speed|attack speed|cast speed");
                var deficits=new List<string>();
                for(int i=0;i<4;i++)
                    if(app.State["summary"][resists[i]].Number<(app.State["resistCaps"][resists[i]].Number??75))
                        deficits.Add(new[]{"fire","cold","lightning","chaos"}[i]+" resistance");
                if(deficits.Count>0) Add("Me faltan","Missing",string.Join("|",deficits));
                box.Children.Add(choices);
                var copy=Ui.Icon("\uE8C8",Local("Copiar y guardar patrón","Copy and save pattern"),()=>{
                    var value=query.Text.Trim();
                    if(value=="") return;
                    try
                    {
                        Clipboard.SetText(value);
                        app.Settings.StashPattern=value;app.Settings.Save();
                        note.Text=Local("Copiado","Copied");
                    }
                    catch(Exception) {note.Text=Local("No se pudo copiar o guardar","Could not copy or save");}
                });
                box.Children.Add(Ui.Row(query,copy));box.Children.Add(note);
            }
            body.Children.Add(stashOpen ? Ui.Card(box,10,10) : (UIElement)box);
        }

        void MapSettings()
        {
            var c=app.Settings;
            body.Children.Add(Ui.Switch(Local("Cronómetro de mapas","Map timer"),c.TrackMaps,on=>{
                c.TrackMaps=on;c.Save();app.UpdateSession();Draw();
            }));
            body.Children.Add(Ui.Switch(Local("Alertas de mapas al copiar","Waystone alerts on copy"),c.MapAlerts,on=>{
                c.MapAlerts=on;c.Save();Draw();
            }));
            body.Children.Add(Ui.Button(Local("Reglas de esta build","Rules for this build")+(ruleEditor?"  −":"  +"),()=>{ruleEditor=!ruleEditor;Draw();},true));
            if(!ruleEditor) return;
            var key=app.RuleKey;
            var rules=app.Rules();
            body.Children.Add(Ui.Text(Local("Texto del juego separado por |. Umbral opcional, por ejemplo critical hit>=30. Se usa el primer número.","Separate game phrases with |. Optional threshold, e.g. critical hit>=30. Uses the first number."),"Soft",12));
            for(int i=0;i<3;i++)
            {
                int index=i;
                body.Children.Add(Ui.Title((Lang.English?new[]{"Danger","Warning","Wanted"}:new[]{"Peligro","Atención","Interés"})[i],new[]{"Bad","Gold","Good"}[i]));
                Input(rules[i],v=>{rules[index]=v;c.MapRulesByBuild[key]=rules;c.Save();});
            }
            body.Children.Add(Ui.Button(Local("Restaurar reglas","Restore rules"),()=>{c.MapRulesByBuild.Remove(key);c.Save();Draw();},true));
        }
    }
}
