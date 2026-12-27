using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Windows.Security.Credentials.UI;
using Microsoft.Win32;

namespace HomeDesk;
public partial class Desk
{
    readonly DispatcherTimer pulse=new(){Interval=TimeSpan.FromSeconds(5)};
    readonly List<Reading> extraReadings=new();
    readonly Dictionary<string,Window> widgets=new();
    readonly Dictionary<string,string> values=new();
    readonly Dictionary<string,TextBlock> labels=new();
    Window? drawer,video;
    string? previousState;
    bool polling,verifying,hotRegistered;
    long lastHardware=-30000,lastVideo=-10000;
    HwndSource? source;
    const int HotId=601;
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr hwnd,uint message,IntPtr wp,IntPtr lp);
    [DllImport("PowrProf.dll")]static extern bool SetSuspendState(bool hibernate,bool forceCritical,bool disableWake);
    static readonly Brush Navy=new SolidColorBrush(Color.FromRgb(16,29,44));
    static readonly Brush Tile=new SolidColorBrush(Color.FromRgb(29,51,73));
    static readonly Brush Mint=new SolidColorBrush(Color.FromRgb(114,233,208));
    static Button Chip(string title)=>new(){Content=title,Background=Tile,Foreground=Brushes.White,
        Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,4,6,4),BorderThickness=new Thickness(0),
        Cursor=System.Windows.Input.Cursors.Hand};
    static TextBlock Caption(string text,double size=14,Brush? color=null)=>new(){
        Text=text,FontSize=size,Foreground=color??Brushes.WhiteSmoke,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,5)};
    static Window Floating(string name,double width)=>new(){
        Title=name,Width=width,SizeToContent=SizeToContent.Height,WindowStyle=WindowStyle.None,
        ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Background=Navy,Topmost=true,FontFamily=new FontFamily("Segoe UI"),
        FontSize=14,WindowStartupLocation=WindowStartupLocation.Manual};
    static DockPanel Heading(Window win,string heading)
    {
        var bar=new DockPanel();
        var close=Chip("✕");close.ToolTip="Cerrar";close.Click+=(_,_)=>win.Close();
        DockPanel.SetDock(close,Dock.Right);bar.Children.Add(close);
        var title=Caption(heading,17,Mint);title.FontWeight=FontWeights.SemiBold;
        title.MouseLeftButtonDown+=(_,e)=>{if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed)win.DragMove();};
        bar.Children.Add(title);return bar;
    }
    void SetupExtras()
    {
        SourceInitialized+=(_,_)=>{
            source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            source?.AddHook(KeyHook);
            BindKey();BindDeck();StartPlus();
        };
        Loaded+=(_,_)=>{
            updates.Tick+=async (_,_)=>await CheckUpdates(false);updates.Start();pulse.Start();_=Poll();_=CheckUpdates(false);
        };
        pulse.Tick+=async (_,_)=>await Poll();
        SystemEvents.SessionSwitch+=SessionChanged;
    }
    void SessionChanged(object sender,SessionSwitchEventArgs e)
    {
        if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.RemoteDisconnect)
            Dispatcher.InvokeAsync(()=>{StopLive();popup?.Close();Local(this,new RoutedEventArgs());});
    }
    void StopLive()
    {
        studio?.Close();pending?.Close();lastStates.Clear();previousState=null;values.Clear();video?.Close();drawer?.Close();
        foreach(var w in widgets.Values.ToArray())w.Close();
    }
    void DisposeExtras()
    {
        StopPlus();SystemEvents.SessionSwitch-=SessionChanged;
        BindDeck(true);
        updates.Stop();pulse.Stop();StopLive();
        if(hotRegistered && source!=null && !source.IsDisposed)UnregisterHotKey(source.Handle,HotId);
    }
    IntPtr KeyHook(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled)
    {
        PlusMessage(message,wp,lp,ref handled);
        if(message==0x0312 && deckKeys.Contains(wp.ToInt32())){handled=true;DeckAction(wp.ToInt32()-700);return IntPtr.Zero;}
        if(message==0x0312 && wp.ToInt32()==HotId){handled=true;Tools(this,new RoutedEventArgs());}
        return IntPtr.Zero;
    }
    bool BindKey()
    {
        if(source==null)return false;
        if(hotRegistered)UnregisterHotKey(source.Handle,HotId);
        hotRegistered=cfg.Extra.Hotkey&&RegisterHotKey(source.Handle,HotId,0x4003,0x48);
        if(cfg.Extra.Hotkey&&!hotRegistered)Status.Text="Ctrl + Alt + H está ocupado por otra aplicación.";
        return hotRegistered||!cfg.Extra.Hotkey;
    }
    async Task<bool> VerifyHello(bool force=false)
    {
        if(!force && !cfg.Extra.Hello)return true;
        if(verifying)return false;
        verifying=true;
        try
        {
            if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))
            {Status.Text="Windows Hello para este panel requiere Windows 11.";return false;}
            if(await UserConsentVerifier.CheckAvailabilityAsync()!=UserConsentVerifierAvailability.Available)
            {Status.Text="Configurá Windows Hello en las opciones de inicio de sesión.";return false;}
            if(!IsVisible)Restore();
            var result=await Windows.Security.Credentials.UI.UserConsentVerifierInterop.RequestVerificationForWindowAsync(
                new WindowInteropHelper(this).Handle,"Confirmá tu identidad para acceder a HomeDesk");
            return result==UserConsentVerificationResult.Verified;
        }
        catch{Status.Text="No se pudo verificar Windows Hello.";return false;}
        finally{verifying=false;}
    }
    async Task Poll()
    {
        if(polling||life.IsCancellationRequested)return;
        polling=true;
        try
        {
            var o=cfg.Extra;
            _=PublishMedia();
            _=CustomSample();
            if((o.Hardware||o.Privacy)&&Environment.TickCount64-lastHardware>=30000)
            {
                lastHardware=Environment.TickCount64;
                bool hw=o.Hardware,privacy=o.Privacy;
                var sample=await Task.Run(()=>ExtraSensors.Read(hw,privacy)).WaitAsync(TimeSpan.FromSeconds(12));
                if(life.IsCancellationRequested||o!=cfg.Extra||hw!=o.Hardware||privacy!=o.Privacy)return;
                extraReadings.Clear();extraReadings.AddRange(sample);
            }
            if(channel==null||server==null||cfg.PushToken=="")return;
            var ct=channel.Token;
            _=RunRules(ct);
            if(ct.IsCancellationRequested)return;
            var names=Options.Entities(o.Favorites).Where(id=>drawer!=null||widgets.ContainsKey(id)).ToList();
            if(o.AutoCamera && o.Trigger!="")names.Add(o.Trigger);
            await Task.WhenAll(names.Distinct().Select(async id=>{
                string value;
                try{value=await server.State(id,ct);}catch{value="Sin conexión";}
                if(ct.IsCancellationRequested||o!=cfg.Extra)return;
                values[id]=value;
                if(labels.TryGetValue(id,out var label))label.Text=value;
                if(widgets.TryGetValue(id,out var widget)&&widget.Tag is TextBlock display)display.Text=value;
                if(id==o.Trigger && o.AutoCamera)
                {
                    bool show=Options.Triggered(previousState,value);previousState=value;
                    if(show)OpenCamera(true);
                }
            }));
        }
        catch{Status.Text="No se pudo actualizar el centro rápido.";}
        finally{polling=false;}
    }
    async void Tools(object sender,RoutedEventArgs e)
    {
        if(drawer!=null){drawer.Close();return;}
        if(!await VerifyHello()||life.IsCancellationRequested)return;
        ShowTools();
    }
    internal void CheckUi()
    {
        ShowTools();
        Pin("sensor.test");
        OpenStudio();
        StopLive();
    }
    void ShowTools()
    {
        var area=SystemParameters.WorkArea;
        var w=Floating("Centro rápido",Math.Min(436,area.Width));drawer=w;
        w.SizeToContent=SizeToContent.Manual;w.Height=area.Height;w.Top=area.Top;w.Left=area.Right-w.Width;
        var body=new StackPanel{Margin=new Thickness(21,12,21,22)};
        w.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        w.Closed+=(_,_)=>{drawer=null;labels.Clear();};
        w.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape)w.Close();};
        body.Children.Add(Heading(w,"HomeDesk   /   Centro rápido"));
        var feedback=Caption("",13,Mint);
        void Add(UIElement c)=>body.Children.Add(c);
        void Section(string label){var t=Caption(label,16,Mint);t.FontWeight=FontWeights.SemiBold;t.Margin=new Thickness(0,18,0,5);Add(t);}
        CheckBox Option(string title,bool value){var c=new CheckBox{Content=title,IsChecked=value,Foreground=Brushes.White,Margin=new Thickness(0,6,0,6)};Add(c);return c;}
        TextBox Field(string title,string value){Add(Caption(title,13));var box=new TextBox{Text=value,Background=Tile,Foreground=Brushes.White,CaretBrush=Brushes.White,Padding=new Thickness(9),BorderThickness=new Thickness(0),MaxLength=840};Add(box);return box;}
        var o=cfg.Extra;
        Add(Caption(cfg.PushToken==""?"Activá los avisos en Mi PC para conectar favoritos y cámaras.":"Estados cada 5 s · hasta 6 favoritos",13));
        foreach(var id in Options.Entities(o.Favorites))
        {
            var card=new StackPanel{Margin=new Thickness(12,7,12,8)};
            card.Children.Add(Caption(id,13));
            labels[id]=Caption(values.GetValueOrDefault(id,"…"),20,Mint);card.Children.Add(labels[id]);
            var row=new WrapPanel();var pin=Chip("Flotar");pin.Click+=(_,_)=>Pin(id);row.Children.Add(pin);
            if(Options.CanToggle(id))row.Children.Add(ToggleButton(id));
            card.Children.Add(row);Add(new Border{Background=new SolidColorBrush(Color.FromRgb(21,40,59)),CornerRadius=new CornerRadius(10),Margin=new Thickness(0,5,0,2),Child=card});
        }
        var fav=Field("Favoritos separados por coma",o.Favorites);
        fav.TextWrapping=TextWrapping.Wrap;
        Add(Caption("Ej. light.sala, sensor.temperatura, switch.lampara",12));
        Section("Cámara en vivo");
        var cam=Field("Entidad de cámara · camera.entrada",o.Camera);
        var trigger=Field("Timbre o movimiento · binary_sensor.timbre",o.Trigger);
        var auto=Option("Permitir apertura por sensor y orden remota",o.AutoCamera);
        Add(Caption("La apertura automática muestra video en pantalla sin pedir Hello. Se cierra a los 30 s.",12));
        var preview=Chip("Ver cámara guardada");preview.Click+=(_,_)=>{
            if(channel==null||cfg.PushToken==""||o.Camera==""){feedback.Text="Guardá una cámara y activá los avisos.";return;}
            w.Close();OpenCamera(false);
        };Add(preview);
        Section("Permisos de control remoto");
        var media=Option("Reproducir, pausar, anterior, siguiente y parar",o.Media);
        var screen=Option("Apagar la pantalla",o.Monitor);
        var power=Option("Solicitar suspensión, reinicio y apagado",o.Power);
        Add(Caption("Las acciones de energía requieren confirmación local. Se cancelan sin respuesta.",12));
        Section("Sensores opcionales");
        var hardware=Option("GPU y temperaturas de LibreHardwareMonitor",o.Hardware);
        var privacy=Option("Uso de cámara y micrófono · solo estado",o.Privacy);
        Section("Windows");
        var hot=Option("Ctrl + Alt + H · abrir o cerrar este panel",o.Hotkey);
        var hello=Option("Windows Hello para el panel web y centro rápido",o.Hello);
        var start=Option("Iniciar en la bandeja al entrar a Windows",IsStartup());
        Add(feedback);
        var save=Chip("Guardar cambios");save.Background=new SolidColorBrush(Color.FromRgb(17,109,103));Add(save);
        save.Click+=async (_,_)=>{
            var ids=Options.Entities(fav.Text);
            var camera=cam.Text.Trim();var alert=trigger.Text.Trim();
            if(ids.Length>6 || ids.Any(id=>!Options.Valid(id))){feedback.Text="Usá hasta 6 identificadores dominio.entidad.";return;}
            if((camera!=""&&(!Options.Valid(camera)||!camera.StartsWith("camera.")))||
               (alert!=""&&(!Options.Valid(alert)||!alert.StartsWith("binary_sensor.")))||
               (auto.IsChecked==true&&camera=="")){feedback.Text="Revisá camera.* y binary_sensor.*";return;}
            if(hello.IsChecked==true&&!o.Hello && !await VerifyHello(true)){feedback.Text="Windows Hello no disponible o cancelado.";return;}
            if(drawer!=w)return;
            try
            {
                if(IsStartup()!=(start.IsChecked==true))SetStartup(start.IsChecked==true);
                o.Camera=camera;o.Trigger=alert;o.AutoCamera=auto.IsChecked==true;
                o.Favorites=string.Join(", ",ids);
                o.Media=media.IsChecked==true;o.Monitor=screen.IsChecked==true;o.Power=power.IsChecked==true;
                o.Hardware=hardware.IsChecked==true;o.Privacy=privacy.IsChecked==true;
                o.Hello=hello.IsChecked==true;o.Hotkey=hot.IsChecked==true;
                if(!BindKey()){o.Hotkey=false;hot.IsChecked=false;}
                cfg.Save();extraReadings.Clear();lastHardware=-30000;
                StopLive();Local(this,new RoutedEventArgs());ShowTools();
            }
            catch{feedback.Text="Error al guardar. Revisá permisos locales y reiniciá.";}
        };
        Section("Actualizaciones privadas");
        AddUpdateControls(body);
        w.Show();
        w.BeginAnimation(Window.LeftProperty,new DoubleAnimation(area.Right,area.Right-w.Width,TimeSpan.FromMilliseconds(205)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        _=Poll();
    }
    Button ToggleButton(string id)
    {
        var button=Chip("Alternar");
        button.Click+=async (_,_)=>{
            if(server==null||channel==null)return;
            button.IsEnabled=false;
            try{if(await VerifyHello() && channel!=null){await server.Toggle(id,channel.Token);await Poll();}}
            catch{button.Content="Reintentar";}
            finally{button.IsEnabled=true;}
        };
        return button;
    }
    void Pin(string id)
    {
        if(widgets.TryGetValue(id,out var old)){old.Activate();return;}
        var w=Floating(id,290);widgets[id]=w;
        var area=SystemParameters.WorkArea;
        w.Left=area.Left+18+widgets.Count*18;w.Top=area.Top+18+widgets.Count*24;
        var p=new StackPanel{Margin=new Thickness(15)};
        p.Children.Add(Heading(w,id));
        var value=Caption(values.GetValueOrDefault(id,"…"),26);w.Tag=value;p.Children.Add(value);
        if(Options.CanToggle(id))p.Children.Add(ToggleButton(id));
        w.Content=p;w.Closed+=(_,_)=>widgets.Remove(id);w.Show();
    }
}
