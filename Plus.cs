using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Windows.UI.Notifications;
using Windows.Data.Xml.Dom;
using Microsoft.Win32;

namespace HomeDesk;
record LocalFile(string Alias,string Path,string Hash);
record Binding(string Key,string Entity);
class Plus
{
    public bool Tts{get;set;}
    public bool Source{get;set;}
    public bool ShareMedia{get;set;}
    public bool MoreSensors{get;set;}
    public bool AutoLogin{get;set;}
    public bool Native{get;set;}
    public bool Programs{get;set;}
    public bool Scripts{get;set;}
    public List<LocalFile> Apps{get;set;}=new();
    public List<LocalFile> Readers{get;set;}=new();
    public List<Binding> Keys{get;set;}=new();
    public string Broker{get;set;}="";
    public string User{get;set;}="";
    public string Password{get;set;}="";
    public string Notify{get;set;}="";
    public int Rate{get;set;}=60;
    public void Revoke(){Tts=Source=ShareMedia=Programs=Scripts=AutoLogin=false;}
}
partial class HomeAssistant
{
    public Task Reply(string text,string tag,CancellationToken ct)=>Webhook("fire_event",new{
        event_type="mobile_app_notification_action",event_data=new{action="REPLY",reply_text=text,tag,device_id=config.Id}
    },ct);
    public Task Climate(string id,double temp,CancellationToken ct)
    {
        if(!Options.Valid(id)||!id.StartsWith("climate.")||!double.IsFinite(temp)||temp is <5 or >95)throw new ArgumentException();
        return Call("services/climate/set_temperature",new{entity_id=id,temperature=temp},ct);
    }
    public Task Activate(string id,CancellationToken ct)
    {
        if(!Options.Valid(id)||id.Split('.')[0] is not ("script" or "scene"))throw new ArgumentException();
        return Call("services/"+id.Split('.')[0]+"/turn_on",new{entity_id=id},ct);
    }
}
public partial class Desk
{
    Plus Extra=>cfg.Extra.Plus;
    const string AppId="RenanEspinar.HomeDesk";
    string popupTag="";
    readonly Dictionary<int,string> shortcuts=new();
    bool locked;
    int monitor=-1;
    IntPtr displayRegistration;
    [DllImport("user32.dll")]static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient,ref Guid id,uint flags);
    [DllImport("user32.dll")]static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    void StartPlus()
    {
        var id=new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47");
        displayRegistration=RegisterPowerSettingNotification(source!.Handle,ref id,0);
        SystemEvents.SessionSwitch+=SessionStatus;
        SetKeys();
    }
    void SessionStatus(object sender,SessionSwitchEventArgs e)
    {
        if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
        {locked=e.Reason==SessionSwitchReason.SessionLock;nextSend=DateTime.MinValue;}
    }
    void StopPlus()
    {
        SystemEvents.SessionSwitch-=SessionStatus;
        if(displayRegistration!=IntPtr.Zero)UnregisterPowerSettingNotification(displayRegistration);
        SetKeys(true);speaker?.Dispose();
    }
    internal static bool ParseKey(string shortcut,out uint mods,out uint key)
    {
        mods=0x4000;key=0;
        var parts=shortcut.ToUpperInvariant().Split('+',StringSplitOptions.TrimEntries);
        foreach(var part in parts.SkipLast(1))
        {
            uint flag=part switch{"CTRL"=>2u,"SHIFT"=>4u,"ALT"=>1u,"WIN"=>8u,_=>0u};
            if(flag==0)return false;
            mods|=flag;
        }
        if(mods==0x4000||!System.Text.RegularExpressions.Regex.IsMatch(parts[^1],@"^([A-Z]|F[1-9]|F1[0-2]|[0-9])$"))return false;
        key=parts[^1].Length==1?parts[^1][0]:(uint)(111+int.Parse(parts[^1][1..]));return true;
    }
    int SetKeys(bool stop=false)
    {
        if(source==null||source.IsDisposed)return 0;
        foreach(var k in shortcuts.Keys)UnregisterHotKey(source.Handle,k);
        shortcuts.Clear();int i=800;
        if(!stop)foreach(var rule in Extra.Keys.Take(20))
        {
            i++;
            if(ParseKey(rule.Key,out uint mods,out uint key)&&RegisterHotKey(source.Handle,i,mods,key))shortcuts[i]=rule.Entity;
        }
        return shortcuts.Count;
    }
    void PlusMessage(int msg,IntPtr wp,IntPtr lp,ref bool handled)
    {
        if(msg==0x218&&wp.ToInt32()==0x8013&&lp!=IntPtr.Zero && Marshal.PtrToStructure<Guid>(lp)==new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47")&&Marshal.ReadInt32(lp,16)==4)
        {monitor=Marshal.ReadInt32(lp,20);nextSend=DateTime.MinValue;}
        if(msg==0x312&&shortcuts.TryGetValue(wp.ToInt32(),out var id)){handled=true;RunShortcut(id);}
    }
    async void RunShortcut(string id)
    {
        if(!DesktopActive()||server==null||channel==null||!await VerifyHello()||channel==null)return;
        try
        {
            if(Options.CanToggle(id))await server.Toggle(id,channel.Token,true);
            else if(id.StartsWith("scene.")||id.StartsWith("script."))await server.Activate(id,channel.Token);
            else Pin(id);
        }catch{Status.Text="Revisá el atajo y los permisos de la entidad.";}
    }
    List<Reading> PlusReadings()
    {
        var r=new List<Reading>();
        if(Extra.Scripts)r.AddRange(custom);
        if(!Extra.MoreSensors)return r;
        r.Add(new("session_locked","Sesión bloqueada",locked,"lock"));
        if(monitor>=0)r.Add(new("display","Pantalla",monitor switch{0=>"off",2=>"dim",_=>"on"},"monitor"));
        try
        {
            var nic=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n=>n.OperationalStatus==OperationalStatus.Up&&
                n.NetworkInterfaceType!=NetworkInterfaceType.Loopback&&n.GetIPProperties().GatewayAddresses.Count>0);
            var address=nic?.GetIPProperties().UnicastAddresses.FirstOrDefault(x=>x.Address.AddressFamily==AddressFamily.InterNetwork);
            if(address!=null)r.Add(new("local_ip","IPv4 local",address.Address.ToString(),"ip-network"));
            if(nic!=null)r.Add(new("adapter","Adaptador",nic.Name,"ethernet"));
        }catch(NetworkInformationException){}
        return r;
    }

    static string ToastKey(string t)=>Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(t)))[..16];
    bool HandleTag(Notice n)
    {
        if(n.Tag=="")return n.Message=="clear_notification";
        if(popupTag==n.Tag)popup?.Close();
        inbox.RemoveAll(i=>i.Tag==n.Tag);
        try{ToastNotificationManager.History.Remove(ToastKey(n.Tag),cfg.Id[..12],AppId);}catch{}
        if(n.Message!="clear_notification")return false;
        StoreInbox();return true;
    }
    bool NativeNotice(Notice n)
    {
        if(!Extra.Native||n.Buttons.Count>0||!Installer.Installed)return false;
        try
        {
            var xml=new XmlDocument();
            xml.LoadXml("<toast><visual><binding template='ToastGeneric'><text/><text/></binding></visual></toast>");
            var texts=xml.GetElementsByTagName("text");
            texts[0].InnerText=n.Title==""?"HomeDesk":n.Title;texts[1].InnerText=n.Message;
            var toast=new ToastNotification(xml){Group=cfg.Id[..12]};
            if(n.Tag!="")toast.Tag=ToastKey(n.Tag);
            var notifier=ToastNotificationManager.CreateToastNotifier(AppId);
            if(notifier.Setting!=NotificationSetting.Enabled)return false;
            notifier.Show(toast);return true;
        }catch{return false;}
    }

    string? injected;
    bool webLogin;
    async Task NavigateHome(Uri uri)
    {
        var web=PanelWeb.CoreWebView2!;
        bool use=Extra.AutoLogin&&uri.Scheme=="https"&&cfg.PushToken!=""&&uri==new Uri(cfg.Address);
        if(origin==uri&&use==webLogin)return;
        if(injected!=null){web.RemoveScriptToExecuteOnDocumentCreated(injected);injected=null;}
        web.WebMessageReceived-=WebRequest;
        web.Settings.IsWebMessageEnabled=true;
        origin=uri;webLogin=use;
        var script=MenuScript(uri);
        if(use)
        {
            var expected=JsonSerializer.Serialize(uri.GetLeftPart(UriPartial.Authority));
            script+="if(window===window.top && location.origin==="+expected+"){window.externalApp={getExternalAuth:s=>chrome.webview.postMessage(JSON.parse(s).callback),revokeExternalAuth:s=>chrome.webview.postMessage(JSON.parse(s).callback)};}";
        }
        var id=await web.AddScriptToExecuteOnDocumentCreatedAsync(script);
        if(origin!=uri||webLogin!=use||life.IsCancellationRequested){web.RemoveScriptToExecuteOnDocumentCreated(id);return;}
        injected=id;
        if(use)web.WebMessageReceived+=WebRequest;
        var path=cfg.RememberDashboard&&uri.AbsoluteUri==cfg.Address?SafeRoute(uri,new Uri(uri,cfg.DashboardPath).AbsoluteUri):"";
        web.Navigate(new Uri(uri,path).AbsoluteUri+(use?"?external_auth=1":""));
    }
    async void WebRequest(object? sender,Microsoft.Web.WebView2.Core.CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            if(!webLogin||!Extra.AutoLogin||cfg.PushToken==""||origin==null||origin.Scheme!="https"||!HomeAssistant.SameOrigin(origin,e.Source))return;
            var name=e.TryGetWebMessageAsString();
            var expected=JsonSerializer.Serialize(origin.GetLeftPart(UriPartial.Authority));
            var web=PanelWeb.CoreWebView2!;
            if(name=="externalAuthSetToken")
                await web.ExecuteScriptAsync("if(self===top&&location.origin==="+expected+")window.externalAuthSetToken(true,"+JsonSerializer.Serialize(new{access_token=cfg.PushToken,expires_in=1800})+");");
            else if(name=="externalAuthRevokeToken")
            {
                Extra.AutoLogin=false;cfg.Save();
                await web.ExecuteScriptAsync("if(self===top&&location.origin==="+expected+")window.externalAuthRevokeToken(true);");
                ResetDashboard();
            }
        }catch{Status.Text="Autenticación web no disponible.";}
    }
}
