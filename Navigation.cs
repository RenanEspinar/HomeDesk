using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;

namespace HomeDesk;

public partial class Desk
{
    bool fullscreen;
    WindowState savedState;
    WindowStyle savedStyle;
    ResizeMode savedResize;
    internal void CheckSurfaces()
    {
        ShowSurface(true);
        if(SettingsHeader.Visibility!=Visibility.Collapsed||SettingsFooter.Visibility!=Visibility.Collapsed||PanelWeb.Visibility!=Visibility.Visible)throw new InvalidOperationException("dashboard chrome");
        ShowSurface(false);
        if(LocalPage.Visibility!=Visibility.Visible||PanelWeb.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("settings");
    }
    void SetupNavigation()
    {
        var menu=icon.ContextMenuStrip=new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Dashboard",null,(_,_)=>OpenHome());
        menu.Items.Add("Centro rápido",null,(_,_)=>Tools(this,new RoutedEventArgs()));
        menu.Items.Add("Configuración de HomeDesk",null,(_,_)=>OpenSettings());
        menu.Items.Add("Ocultar en bandeja",null,(_,_)=>Tray(this,new RoutedEventArgs()));
        menu.Items.Add("Salir",null,(_,_)=>Close());
        icon.DoubleClick+=(_,_)=>OpenHome();
        icon.Visible=Array.IndexOf(Environment.GetCommandLineArgs(),"--self-test")<0;
        PreviewKeyDown+=(_,e)=>{
            if(e.IsRepeat)return;
            if(e.Key==Key.OemComma && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;OpenSettings();}
            else if(e.Key==Key.F11&&PanelWeb.IsVisible){e.Handled=true;SetFull(!fullscreen);}
            else if(e.Key==Key.Escape&&fullscreen){e.Handled=true;SetFull(false);}
        };
        void UpdateLan()=>Lan.Visibility=Address.Text.TrimStart().StartsWith("http://",StringComparison.OrdinalIgnoreCase)?Visibility.Visible:Visibility.Collapsed;
        Address.TextChanged+=(_,_)=>UpdateLan();UpdateLan();
    }
    void OpenHome()
    {
        Restore();
        if(server!=null)Dashboard(this,new RoutedEventArgs());
        else ShowSurface(false);
    }
    void OpenSettings(){ShowSurface(false);Restore();}
    void ShowSurface(bool dashboard)
    {
        var local=dashboard?Visibility.Collapsed:Visibility.Visible;
        SettingsHeader.Visibility=SettingsFooter.Visibility=LocalPage.Visibility=local;
        PanelWeb.Visibility=dashboard?Visibility.Visible:Visibility.Collapsed;
        if(!dashboard||cfg.FullDashboard)SetFull(dashboard&&cfg.FullDashboard);
    }
    void SetFull(bool enable)
    {
        if(fullscreen==enable)return;
        fullscreen=enable;
        if(enable)
        {
            savedState=WindowState;savedStyle=WindowStyle;savedResize=ResizeMode;
            WindowState=WindowState.Normal;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            WindowState=WindowState.Maximized;
        }
        else
        {
            WindowState=WindowState.Normal;WindowStyle=savedStyle;ResizeMode=savedResize;WindowState=savedState;
        }
    }
    void SaveDisplay(object sender,RoutedEventArgs e)
    {
        cfg.DashboardFirst=OpenFirst.IsChecked==true;cfg.FullDashboard=StartFull.IsChecked==true;
        cfg.RememberDashboard=RememberView.IsChecked==true;
        if(!cfg.RememberDashboard)cfg.DashboardPath="";
        try{cfg.Save();Status.Text="Preferencias de pantalla guardadas.";}
        catch{Status.Text="No se pudieron guardar las preferencias de pantalla.";}
    }
    internal static string SafeRoute(Uri host,string target)
    {
        if(!HomeAssistant.SameOrigin(host,target))return "";
        var path=new Uri(target).AbsolutePath;
        return path.Length<=384&&Regex.IsMatch(path,@"^/(?:lovelace|dashboard-[a-zA-Z0-9_-]+|[a-zA-Z0-9_]+-[a-zA-Z0-9_-]+)(?:/[\w-]+)*/?$")?path:"";
    }
    void RememberRoute(string target)
    {
        if(origin==null||server==null||!cfg.RememberDashboard||life.IsCancellationRequested)return;
        var path=SafeRoute(origin,target);
        if(path==""||path==cfg.DashboardPath)return;
        cfg.DashboardPath=path;
        try{cfg.Save();}catch{Status.Text="No se pudo guardar la última vista.";}
    }
    void PanelCommand(object? sender,CoreWebView2WebMessageReceivedEventArgs e)
    {
        if(origin==null||!PanelWeb.IsVisible||!HomeAssistant.SameOrigin(origin,e.Source))return;
        if(e.WebMessageAsJson=="\"homedesk.settings\"")OpenSettings();
    }
    internal static string MenuScript(Uri uri)
    {
        using var reader=new StreamReader(typeof(Desk).Assembly.GetManifestResourceStream("HomeDesk.Sidebar.js")!);
        return reader.ReadToEnd().Replace("__ORIGIN__",System.Text.Json.JsonSerializer.Serialize(uri.GetLeftPart(UriPartial.Authority)));
    }
}
