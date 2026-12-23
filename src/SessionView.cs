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
        ZoneLog zoneLog=new ZoneLog();
        internal void SetTracking(bool enabled)
        {
            Settings.TrackMaps=enabled;
            Session.SuspendMap();
            zoneLog=new ZoneLog();
            lastPoll=DateTime.UtcNow;
            Settings.Save();
            UpdateSession();
        }
        readonly DispatcherTimer playTimer=new DispatcherTimer(DispatcherPriority.Background){ Interval=TimeSpan.FromSeconds(1) };
        string clientLog;
        internal bool LogFound => clientLog != null;
        DateTime lastPoll,findAfter,nextStrip;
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
            if(polling || Quitting || (!Settings.TrackMaps && !Settings.LiveXp) || !front) {lastPoll=DateTime.UtcNow;return;}
            var now=DateTime.UtcNow;
            bool game=Native.IsGame(Native.ForegroundProcess());
            double elapsed=(now-lastPoll).TotalSeconds;
            lastPoll=now;
            if(!game) return;
            polling=true;
            try
            {
                if(Settings.LiveXp && Settings.Source=="" && Session.Baseline is double baseline && now>=nextStrip)
                {
                    nextStrip=now.AddSeconds(2);
                    var gameHandle=gameWindow;
                    var sample=await Task.Run(()=>XpStrip.Read(gameHandle));
                    if(Quitting) return;
                    if(Settings.LiveXp && Session.Baseline==baseline && gameHandle==gameWindow)
                        Session.RecordLive(sample,baseline,now);
                }
                if(!Settings.TrackMaps && !Settings.LiveXp){UpdateSession();return;}
                if(clientLog==null && now>=findAfter)
                {
                    findAfter=now.AddSeconds(30);
                    clientLog=await Task.Run(FindLog);
                }
                if(clientLog==null) { UpdateSession(); return; }
                var reader=zoneLog;
                var events=await Task.Run(()=>reader.Read(clientLog));
                if(reader!=zoneLog) return;
                if(Quitting || (!Settings.TrackMaps && !Settings.LiveXp)) return;
                if(Settings.TrackMaps) Session.Tick(elapsed,true);
                foreach(var line in events)
                    if(Settings.TrackMaps || line.Contains("] : ")) Session.Enter(line);
                UpdateSession();
            }
            catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) { clientLog=null; }
            finally { polling=false; }
        }
        internal void UpdateSession()
        {
            if(dock!=null && dock.ShowClock(Settings.TrackMaps && Session.InMap ? PlaySession.Clock(Session.Current) : null)) Arrange();
            dock?.SetLevel(Session.LiveNow ? LevelCurve.Level(Session.Experience.Value) : State?["level"].Int??0);
            dock?.Experience(Session.Experience,Session.Rate,Session.LiveNow);
            panel?.UpdateSession();
        }
    }

    partial class PanelWindow
    {
        bool stashOpen,ruleEditor,sessionOpen;
        TextBlock progressLabel;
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
        Button ProfileBar(string caption,bool open,Action toggle)
        {
            var mark=Ui.Text(open?"−":"+","Gold",16);
            var button=Ui.Button("",()=>{
                toggle();
                open=!open;
                mark.Text=open?"−":"+";
            },true);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Margin=new Thickness(0,1,0,4);
            button.Padding=new Thickness(10,4,10,4);
            button.MinHeight=32;
            button.Res(Control.BackgroundProperty,"Filter");
            var label=Ui.Text(caption,"Text",15);
            label.FontFamily=Ui.Heading;
            button.Content=Ui.Row(label,mark);
            System.Windows.Automation.AutomationProperties.SetName(button,caption);
            return button;
        }

        void SessionFold()
        {
            liveClock=null;
            var host=new StackPanel();
            var caption=Local("Sesión","Session");
            var bar=ProfileBar(caption,sessionOpen,()=>{
                sessionOpen=!sessionOpen;
                host.Children.Clear();
                liveClock=null;
                if(sessionOpen) DrawSession(host);
                app.UpdateSession();
                app.Arrange();
            });
            body.Children.Add(bar);
            body.Children.Add(host);
            if(sessionOpen) DrawSession(host);
        }

        void DrawSession(StackPanel host)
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
            progressLabel=Ui.Text("","Soft",12);
            session.Children.Add(progressLabel);
            session.Margin=new Thickness(5,3,5,5);
            host.Children.Add(session);
            if(app.Settings.TrackMaps) { host.Children.Add(Ui.Rule(6));host.Children.Add(Ui.Title(Local("Últimos mapas","Recent maps"),"Gold")); }
            liveHistory=Ui.Text("","Text",14);liveHistory.LineHeight=25;
            previousHistory=null;
            if(app.Settings.TrackMaps) host.Children.Add(liveHistory);
            UpdateSession();
        }
        static string Local(string es,string en)=>Lang.English?en:es;
        internal void UpdateSession()
        {
            if(!sessionOpen || liveClock==null || tab!="Personaje") return;
            var s=app.Session;
            liveName.Text=!app.Settings.TrackMaps ? Local("Cronómetro desactivado","Timer disabled") :
                !app.LogFound && s.Maps==0 ? Local("Esperando el registro del juego","Waiting for game log") :
                s.InMap ? Local("Mapa en curso","In map") : s.Maps>0 ? Local("Último mapa","Last map") : Local("Esperando el primer mapa","Waiting for the first map");
            liveClock.Text=PlaySession.Clock(s.Current);
            liveAverage.Text=PlaySession.Clock(s.Average);
            liveTotal.Text=PlaySession.Clock(s.Total);
            liveMaps.Text=s.Maps.ToString();
            liveXp.Text=s.Rate.HasValue ? s.Rate.Value.ToString("N0") : "–";
            liveDelta.Text=s.Rate.HasValue ? s.CurrentGain.ToString("+#,0;-#,0;0") : "–";
            if (s.Experience is double xp && app.Settings.Source=="")
            {
                int level=LevelCurve.Level(xp);
                string progress=(100*LevelCurve.Fraction(level,xp)).ToString("0.0")+"%";
                string mode=s.LiveNow?Local("En vivo ≈","Live ≈"):Local("Última importación","Last import");
                progressLabel.Text=mode+"  ·  "+progress+"  ·  "+(level>=100?"MAX":Local("Próximo nivel ","Next level ")+LevelCurve.Eta(xp,s.Rate));
                if(s.WaitingForBaseline) progressLabel.Text+="\n"+Local("Esperando la primera lectura de la sesión.","Waiting for the first reading of this session.");
                else if(!s.Rate.HasValue) progressLabel.Text+="\n"+Local("XP/h requiere un minuto entre lecturas.","XP/h needs a minute between readings.");
            }
            else progressLabel.Text=Local("XP disponible con el personaje importado.","XP requires an imported character.");
            string history=string.Join("\n",s.Recent.Select(m=>PlaySession.Clock(m.seconds)+"     "+m.name
                +(m.deaths>0 ? Local("  ·  Muertes ","  ·  Deaths ")+m.deaths : "")
                +(m.returns>0 ? Local("  ·  Reingresos ","  ·  Re-entries ")+m.returns : "")));
            if(history!=previousHistory)
            {
                previousHistory=history;
                liveHistory.Text=history!=""?history:Local("Al entrar a un mapa vas a ver su duración acá.","Enter a map to see its duration here.");
            }
        }

        string stashDraft,stashName;
        void StashTools()
        {
            var box=new StackPanel();
            var toggle=ProfileBar(Local("Buscar en el alijo","Stash search"),stashOpen,()=>{stashOpen=!stashOpen;Draw();});
            box.Children.Add(toggle);
            if(stashOpen)
            {
                box.Children.Add(Ui.Rule(7));
                box.Children.Add(Ui.Text(Local("Copiá un patrón y pegalo en la búsqueda del alijo.","Copy a pattern and paste it into stash search."),"Soft",12));
                var query=Ui.Box(stashDraft??app.Settings.StashPattern);
                query.TextChanged+=(s,e)=>stashDraft=query.Text;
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
                int page=1;
                foreach(var pattern in StashGroups.Build(GuideNext().Select(g=>g.Name)))
                {
                    Add("Guía "+page,"Guide "+page,pattern);
                    page++;
                }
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
                box.Children.Add(Ui.Row(query,copy));
                var library=app.Settings.StashLibrary;
                var name=Ui.Box(stashName??"");
                name.MaxLength=32;
                name.TextChanged+=(s,e)=>stashName=name.Text;
                box.Children.Add(Ui.Text(Local("Nombre del patrón","Pattern name"),"Soft",12));
                var save=Ui.Icon("\uE74E",Local("Guardar patrón","Save pattern"),()=>{
                    var key=name.Text.Trim();
                    if(key=="" || query.Text.Trim()==""){note.Text=Local("Completá el nombre y el patrón","Enter a name and pattern");return;}
                    library[key]=query.Text.Trim();app.Settings.Save();Draw();
                });
                box.Children.Add(Ui.Row(name,save));
                box.Children.Add(note);
                foreach(var pair in library.OrderBy(x=>x.Key))
                {
                    var use=Ui.Chip(pair.Key,false,()=>{name.Text=pair.Key;query.Text=pair.Value;});
                    use.ToolTip=pair.Value;
                    box.Children.Add(Ui.Row(use,Ui.Icon("\uE74D",Local("Eliminar patrón","Delete pattern"),()=>{
                        library.Remove(pair.Key);app.Settings.Save();Draw();
                    })));
                }
            }
            body.Children.Add(box);
        }

        void MapSettings()
        {
            var c=app.Settings;
            body.Children.Add(Ui.Switch(Local("Leer barra de XP en vivo","Read live XP bar"),c.LiveXp,on=>{
                c.LiveXp=on;app.Session.Live.Clear();c.Save();app.UpdateSession();Draw();
            }));
            body.Children.Add(Ui.Text(Local("Solo lee la franja de XP del juego en primer plano. No guarda imágenes. Si falla, usa la última importación.","Reads only the XP strip while the game is focused. No images saved. Falls back to the last import."),"Soft",12));
            body.Children.Add(Ui.Switch(Local("Cronómetro de mapas","Map timer"),c.TrackMaps,on=>{
                app.SetTracking(on);Draw();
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
