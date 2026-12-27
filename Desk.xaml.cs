using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Windows.Devices.Geolocation;
using Forms=System.Windows.Forms;

namespace HomeDesk;

public partial class Desk : Window
{
    Settings cfg=Settings.Load();
    HomeAssistant? server;
    CancellationTokenSource life=new(), geoLife=new();
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(5)};
    readonly Forms.NotifyIcon icon=new(){Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),Text="HomeDesk"};
    DateTime nextSend, nextGeo;
    bool busy, opening;
    Uri? origin;
    public Desk()
    {
        InitializeComponent();
        SetupExtras();LoadInbox();
        PcName.Text=cfg.Name;
        if(cfg.Address!=""){ Address.Text=cfg.Address; Lan.IsChecked=cfg.Address.StartsWith("http://"); }
        RefreshConfig();
        SetupNavigation();
        Closed+=(_,_)=>{DisposeExtras();CloseChannel();life.Cancel();geoLife.Cancel();timer.Stop();server?.Dispose();icon.Dispose();PanelWeb.Dispose();};
        timer.Tick+=async (_,_)=>await Tick();
        Loaded+=async (_,_)=>{
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--tray")>=0)Tray(this,new RoutedEventArgs());
            else if(server!=null&&cfg.DashboardFirst)Dashboard(this,new RoutedEventArgs());
            if(server!=null && channel==null && cfg.PushToken!="")StartChannel(cfg.PushToken);
            await Tick();
            if(!life.IsCancellationRequested)timer.Start();
        };
    }
    void Restore(){Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();}
    void Tray(object sender,RoutedEventArgs e){icon.Visible=true;Hide();}
    void RefreshConfig()
    {
        bool paired=cfg.Hook!="";
        OpenFirst.IsChecked=cfg.DashboardFirst;RememberView.IsChecked=cfg.RememberDashboard;StartFull.IsChecked=cfg.FullDashboard;
        TitlePC.Text=cfg.Name;
        Title=$"HomeDesk 0.7.0  ·  Perfil {Settings.Slot}  ·  {cfg.Name}";
        Setup.Visibility=paired?Visibility.Collapsed:Visibility.Visible;
        Paired.Visibility=paired?Visibility.Visible:Visibility.Collapsed;
        PcName.IsEnabled=Address.IsEnabled=Lan.IsEnabled=!paired;
        Geo.IsChecked=cfg.Location;
        GeoStatus.Text=cfg.Location?"Ubicación pendiente":"Ubicación desactivada";
        if(paired)
        {
            server=new(cfg);
            PushOptions.Visibility=Visibility.Visible;
            LinkState.Text="Desconectado";

        }
    }
    Uri BaseUrl()=>HomeAssistant.Validate(Address.Text,Lan.IsChecked==true);
    static string Explain(Exception ex)=>ex switch {
        ArgumentException or InvalidOperationException=>ex.Message,
        OperationCanceledException=>"Tiempo de espera agotado.",
        IOException or UnauthorizedAccessException=>"Revisá los permisos de almacenamiento local.",
        _=>"No se pudo conectar. Revisá la dirección, la red y el certificado."
    };
    async void Pair(object sender,RoutedEventArgs e)
    {
        if(busy || opening) return;
        busy=true;
        Address.IsEnabled=PcName.IsEnabled=Lan.IsEnabled=LinkButton.IsEnabled=false;
        try
        {
            var uri=BaseUrl();
            if(PcName.Text.Trim()=="" || Secret.Password.Length==0) throw new ArgumentException("Ingresá nombre y token.");
            if(uri.Scheme=="http" && MessageBox.Show("El token y los datos viajarán sin cifrar a "+uri+". ¿Confiás en esta red y destino?","HTTP local",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            var candidate=new Settings{Extra=cfg.Extra,Address=uri.AbsoluteUri,Name=PcName.Text.Trim(),Id=cfg.Id};
            using var api=new HomeAssistant(candidate);
            Status.Text="Registrando el equipo…";
            var request=api.Pair(Secret.Password.Trim(),life.Token);
            Secret.Clear();
            await request;
            life.Token.ThrowIfCancellationRequested();
            candidate.Save();cfg=candidate;RefreshConfig();
            Status.Text="Equipo vinculado. Iniciando sensores…";
        }
        catch(Exception ex){Status.Text=Explain(ex);}
        finally{Secret.Clear();busy=false;if(server==null)Address.IsEnabled=PcName.IsEnabled=Lan.IsEnabled=LinkButton.IsEnabled=true;}
        if(server!=null){if(cfg.DashboardFirst)Dashboard(this,new RoutedEventArgs());await Tick(true);}
    }
    async Task Tick(bool force=false)
    {
        if(busy)return;
        busy=true;SyncButton.IsEnabled=false;
        var ct=life.Token;
        try
        {
            var data=Computer.Read();
            data.AddRange(extraReadings);
            data.AddRange(PlusReadings());
            data.AddRange(activity.Sample(cfg.Extra));
            Cards.ItemsSource=data;
            if(server==null || (!force && DateTime.UtcNow<nextSend))return;
            nextSend=DateTime.UtcNow.AddMinutes(1);
            Status.Text="Actualizando entidades…";
            await server.Sync(data,cfg.Save,ct);
            ct.ThrowIfCancellationRequested();
            Status.Text=$"Vinculado  ·  {data.Count} sensores  ·  Último envío {DateTime.Now:HH:mm:ss}";
            if(cfg.Location && DateTime.UtcNow>=nextGeo)
            {
                nextGeo=DateTime.UtcNow.AddMinutes(5);
                var geoToken=geoLife.Token;
                try
                {
                    var point=await Computer.Position();
                    geoToken.ThrowIfCancellationRequested();
                    await server.Locate(point,geoToken);
                    if(!geoToken.IsCancellationRequested)GeoStatus.Text=$"Ubicación enviada a las {DateTime.Now:HH:mm}";
                }
                catch{if(!geoToken.IsCancellationRequested)GeoStatus.Text="Ubicación no disponible. Revisá los permisos de Windows.";}
            }
        }
        catch(Exception ex){if(!ct.IsCancellationRequested)Status.Text=Explain(ex)+" Reintento automático.";}
        finally{busy=false;SyncButton.IsEnabled=true;}
    }
    async void SyncNow(object sender,RoutedEventArgs e)=>await Tick(true);
    async void ToggleGeo(object sender,RoutedEventArgs e)
    {
        Geo.IsEnabled=false;
        var current=cfg;
        geoLife.Cancel();geoLife=new();
        try
        {
            if(Geo.IsChecked==true && await Geolocator.RequestAccessAsync()!=GeolocationAccessStatus.Allowed)
                throw new UnauthorizedAccessException();
            if(current!=cfg)return;
            cfg.Location=Geo.IsChecked==true;cfg.Save();
            GeoStatus.Text=cfg.Location?"Ubicación pendiente":"Ubicación desactivada";
            nextGeo=DateTime.MinValue;
            if(cfg.Location){nextSend=DateTime.MinValue;await Tick(true);}
        }
        catch{current.Location=false;Geo.IsChecked=false;GeoStatus.Text="Ubicación detenida. Revisá permisos y configuración local.";}
        finally{Geo.IsEnabled=true;}
    }
    async void Forget(object sender,RoutedEventArgs e)
    {
        if(!Geo.IsEnabled)return;
        if(opening || MessageBox.Show("Se detendrá la sincronización y se borrará la conexión local. Eliminá también el dispositivo en Mobile App de Home Assistant. ¿Continuar?","Desvincular",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        IsEnabled=false;StopLive();CloseChannel();life.Cancel();geoLife.Cancel();timer.Stop();server?.Dispose();
        try
        {
            if(IsStartup())SetStartup(false);
            ClearInbox();
            new Settings().Save();
            if(PanelWeb.CoreWebView2!=null)await PanelWeb.CoreWebView2.Profile.ClearBrowsingDataAsync();
            MessageBox.Show("Conexión local eliminada. Abrí HomeDesk de nuevo para vincular otro servidor.");
        }
        catch{MessageBox.Show("No se pudo completar el borrado. Eliminá la integración en el servidor y la carpeta local de HomeDesk.");}
        Close();
    }
    void Local(object sender,RoutedEventArgs e){ShowSurface(false);}
    async void Dashboard(object sender,RoutedEventArgs e)
    {
        if(opening)return;
        opening=true;
        if(!await VerifyHello()){opening=false;return;}
        try
        {
            var uri=BaseUrl();
            if(PanelWeb.CoreWebView2==null)
            {
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Settings.Folder,"Browser",cfg.Id));
                await PanelWeb.EnsureCoreWebView2Async(env);
                var web=PanelWeb.CoreWebView2 ?? throw new InvalidOperationException();
                web.Settings.AreHostObjectsAllowed=false;web.Settings.IsWebMessageEnabled=false;
                web.SourceChanged+=(_,_)=>RememberRoute(web.Source);
                web.WebMessageReceived+=PanelCommand;
                web.NewWindowRequested+=(_,args)=>args.Handled=true;
                web.DownloadStarting+=(_,args)=>args.Cancel=true;
                web.PermissionRequested+=(_,args)=>args.State=CoreWebView2PermissionState.Deny;
                web.NavigationStarting+=(_,args)=>{if(origin==null?args.Uri!="about:blank":!HomeAssistant.SameOrigin(origin,args.Uri))args.Cancel=true;};
                web.NavigationCompleted+=(_,args)=>{if(!args.IsSuccess&&args.WebErrorStatus!=Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.OperationCanceled){origin=null;Status.Text="No se pudo abrir el panel. Verificá la conexión y la dirección.";Local(this,new RoutedEventArgs());}};
            }
            ShowSurface(true);
            await NavigateHome(uri);
            if(PanelWeb.IsVisible)PanelWeb.Focus();
        }
        catch(Exception ex){Status.Text=ex is ArgumentException?ex.Message:"Comprobá la instalación de Microsoft Edge WebView2 Runtime.";Local(sender,e);}
        finally{opening=false;}
    }
}
