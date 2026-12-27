using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace HomeDesk;
static class Program
{
    internal static bool Restart;
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Length==1&&args[0]=="--machine-service")
        {System.ServiceProcess.ServiceBase.Run(new MachineService());return 0;}
        if(args.Contains("--self-test"))
        {
            try
            {
                Check().GetAwaiter().GetResult();
                var app=new Application();
                var desk=new Desk();
                desk.CheckSurfaces();desk.CheckUi();
                desk.ShowNotice("Prueba","Aviso de prueba de HomeDesk");
                desk.Close();
                Directory.Delete(Settings.Folder,true);
                File.WriteAllText("self-test.txt","PASS: Wake on LAN, dashboard routes and menu, WPF startup, Windows sensors, URL policy, DPAPI, pairing, registration, repeat updates, location, popup, WS authentication and command permissions, quick panel, widgets, JPEG framing, actions, Studio, DPAPI profile isolation, rule transitions, lighting, Assist, aliases, permissions, hotkeys, export and media package.");
                return 0;
            }
            catch(Exception ex){File.WriteAllText("self-test.txt",ex.ToString());return 1;}
        }
        using var mutex=new Mutex(true,@"Local\RenanEspinar.HomeDesk",out bool first);
        if(!first && args.Contains("--switch"))
        {
            try{first=mutex.WaitOne(TimeSpan.FromSeconds(8));}catch(AbandonedMutexException){first=true;}
        }
        if(!first){MessageBox.Show("HomeDesk ya está abierto. Revisá la bandeja del sistema.");return 0;}
        try
        {
            var result=new Application().Run(new Desk());
            if(Restart)System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!,"--switch"){UseShellExecute=false});
            else {mutex.ReleaseMutex();mutex.Dispose();Installer.ApplyOnExit();}
            return result;
        }
        catch{MessageBox.Show("No se pudo iniciar HomeDesk. Revisá el acceso a %LOCALAPPDATA%\\HomeDesk.");return 1;}
    }
    static void Assert(bool ok){if(!ok)throw new Exception("Contract check failed");}
    static async Task Check()
    {
        foreach(var bad in new[]{"http://example.org","https://a@b","https://ha.test/path","file:///temp","http://172.32.1.2"})
        {
            try{HomeAssistant.Validate(bad,true);throw new Exception("Invalid URL accepted");}catch(ArgumentException){}
        }
        var uri=HomeAssistant.Validate("http://192.168.1.9:8123",true);
        Assert(Desk.SafeRoute(uri,"http://192.168.1.9:8123/dashboard-casa/luz?token=hidden#detail")=="/dashboard-casa/luz");
        Assert(Desk.SafeRoute(uri,"http://192.168.1.9:8123/auth/authorize")=="");
        Assert(Desk.SafeRoute(uri,"http://192.168.1.10:8123/lovelace/0")=="");
        Assert(Desk.MenuScript(uri).Contains("homedesk.settings"));
        Assert(!HomeAssistant.SameOrigin(uri,"http://192.168.1.9:8888/"));
        Assert(Computer.Read().Any(r=>r.Id=="memory"));
        var mock=new Fake();
        var cfg=new Settings{Address="https://ha.test/"};
        using var api=new HomeAssistant(cfg,mock);
        await api.Pair("fixture",default);
        Assert(cfg.Hook=="test");
        var protectedBytes=System.Security.Cryptography.ProtectedData.Protect(new byte[]{42},null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
        Assert(System.Security.Cryptography.ProtectedData.Unprotect(protectedBytes,null,System.Security.Cryptography.DataProtectionScope.CurrentUser)[0]==42);
        var sample=new List<Reading>{new("battery","Batería",61,"battery","%","battery"),new("ac","Corriente",true,"power-plug",null,"plug")};
        await api.Sync(sample,()=>{},default);
        await api.Sync(sample,()=>{},default);
        await api.EnablePush(default);
        await CheckPush();
        Assert(Desk.ParseKey("Ctrl+Alt+L",out _,out _)&&!Desk.ParseKey("L",out _,out _));
        cfg.Extra.Plus.Notify="notify.mobile_app_test";cfg.Extra.Plus.Password="secret-sentinel";
        Assert(Portable.Export(cfg.Extra).Safe()&&!JsonSerializer.Serialize(Portable.Export(cfg.Extra)).Contains("secret-sentinel"));
        Assert(!MusicLink.Package(cfg).Contains("secret-sentinel"));
        var nic=new WakeAdapter("Wi-Fi","Wireless","Wi-Fi","02:00:00:00:00:01","192.168.1.93",26,"Activado",true);
        Assert(Wake.Broadcast(nic.Host,26)=="192.168.1.127"&&Wake.Broadcast("10.1.2.3",16)=="10.1.255.255");
        Assert(Wake.Broadcast("8.8.8.8",24)==""&&Wake.Broadcast("192.168.1.255",24)==""&&Wake.Broadcast("10.0.0.4",32)=="");
        Assert(Wake.Match("Other\r\nWireless\r\n","Wireless")=="Sí"&&Wake.Match("","Wireless")=="Sin datos");
        Assert(!Wake.Package(cfg,nic,"").Contains("shutdown"));
        foreach(var bad in new[]{"notify.fake","notify.mobile_app_x\ninvalid","notify.mobile_app_"})
        {
            try{Wake.Package(cfg,nic,bad);throw new Exception("Invalid notify accepted");}catch(ArgumentException){}
        }
        var wake=Wake.Package(cfg,nic,cfg.Extra.Plus.Notify);
        Assert(wake.Contains("homedesk_command: shutdown")&&wake.Contains("wake_on_lan.send_magic_packet")&&!wake.Contains("secret-sentinel"));
        File.WriteAllText("test-wake.yaml",wake);
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true")await Wake.Inspect().WaitAsync(TimeSpan.FromSeconds(20));
        File.WriteAllText("test-package.yaml",MusicLink.Package(cfg));
        var reply=Notice.Parse(JsonSerializer.Deserialize<JsonElement>("""{"id":1,"type":"event","event":{"message":"homedesk","data":{"homedesk_command":"tts","value":"Hello"}}}"""));
        Assert(reply?.Argument=="Hello" && !cfg.Extra.Plus.Tts);
        Assert(!Desk.GoodAlias("C:/path")&&Desk.GoodAlias("work"));
        Assert(!cfg.Extra.Plus.Programs&&!cfg.Extra.Plus.Scripts);
        var rule=new Rule("binary_sensor.test","on","Encender","light.sala");
        Assert(rule.Valid()&&!rule.Fires(null,"on")&&rule.Fires("off","on")&&!rule.Fires("on","on"));
        Assert(!(rule with {Target="lock.front"}).Valid());
        Assert((rule with {Match=">25"}).Fires("25","26")&&!(rule with {Match="<20"}).Fires("10","8"));
        Assert(!(rule with {Source="@time",Match="25:00"}).Valid());
        Assert(Settings.Profile(1)!=Settings.Profile(2));
        var profileA=new Settings{Name="Workshop",PushToken="test-unique-private-A"};
        var profileB=new Settings{Name="Apartment",PushToken="test-unique-private-B"};
        profileA.Extra.Rules.Add(rule);
        profileA.SaveSlot(2);profileB.SaveSlot(3);
        Assert(Settings.LoadSlot(2).PushToken==profileA.PushToken && Settings.LoadSlot(3).PushToken==profileB.PushToken);
        Assert(Settings.LoadSlot(2).Extra.Rules.Single()==rule && Settings.LoadSlot(3).Extra.Rules.Count==0);
        Assert(Settings.Load().Hook=="" && Settings.Load().PushToken=="");
        Assert(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Settings.Profile(2))).Contains(profileA.PushToken));
        Assert(!new Options().AutoInstall && !new Options().History && !new Options().Foreground);
        cfg.PushToken="test-fixture";
        await api.SetDevice(rule,default);
        await api.Light("light.sala",80,"RGB",100,0,50,3200,default);
        Assert(await api.Converse("Luz",default)=="OK");
        cfg.PushToken="";
        var controls=new Options();
        Assert(!controls.Allows("restart")&&!controls.Allows("next"));
        controls.Media=true;controls.Power=true;
        Assert(controls.Allows("next")&&controls.Allows("sleep")&&!controls.Allows("unknown"));
        Assert(!Options.Valid("camera.x/../x") && !Options.CanToggle("lock.front") && Options.CanToggle("light.desk"));
        Assert(!Options.Triggered(null,"on")&&Options.Triggered("off","on"));
        var sampleNotice=Notice.Parse(JsonSerializer.Deserialize<JsonElement>("""{"id":1,"type":"event","event":{"message":"Hi","data":{"actions":[{"action":"OPEN","title":"Test"},{"action":"URI","title":"URL"}]}}}"""));
        Assert(sampleNotice!.Buttons.Count==1);
        await api.Answer("OPEN",default);
        int images=0;
        await HomeAssistant.ExtractJpeg(new MemoryStream(new byte[]{0,255,216,4,255,217,255,216,5,255,217}),b=>{Assert(b.Length==5);images++;},default);
        Assert(images==2);
        await api.Locate(new{gps=new[]{1.0,2.0},gps_accuracy=10},default);
        Assert(mock.Count==2 && mock.Locations==1);
    }
    static async Task CheckPush()
    {
        using var socket=new MockSocket();
        await Push.Subscribe(socket,"fixture","test",default);
        Assert(socket.Sent.Count==2 && socket.Sent[0].GetProperty("access_token").GetString()=="fixture");
        Assert(socket.Sent[1].GetProperty("type").GetString()=="mobile_app/push_notification_channel" &&
               !socket.Sent[1].TryGetProperty("access_token",out _));
        var denied=new MockSocket{Reject=true};
        try{await Push.Subscribe(denied,"bad","test",default);throw new Exception("Invalid login accepted");}
        catch(UnauthorizedAccessException){Assert(denied.Sent.Count==1);}
        Notice? Parse(string message,string command,int id=1)=>Notice.Parse(JsonSerializer.SerializeToElement(
            new{type="event",id,@event=new{message,title="Puerta",data=new{homedesk_command=command}}}));
        Assert(Parse("lock","lock") is {Command:"",Title:"Puerta"});
        Assert(Parse("homedesk","lock",2)==null);
        Assert(!Parse("homedesk","unsupported")!.Allowed(true,true));
        var l=Parse("homedesk","lock")!;
        Assert(!l.Allowed(true,false) && l.Allowed(false,true));
        foreach(var key in new[]{"volume_up","volume_down","mute_toggle"})
        {
            var a=Parse("homedesk",key)!;
            Assert(!a.Allowed(false,true) && a.Allowed(true,false));
        }
    }
    class Fake:HttpMessageHandler
    {
        public int Count, Locations;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            var j=JsonSerializer.Deserialize<JsonElement>(await req.Content!.ReadAsStringAsync(ct));
            string result;
            if(req.RequestUri!.AbsolutePath=="/api/mobile_app/registrations")
            {
                Assert(req.Headers.Authorization?.Parameter=="fixture" && j.GetProperty("os_name").GetString()=="Windows");
                result="""{"webhook_id":"test"}""";
            }
            else if(req.RequestUri.AbsolutePath=="/api/services/light/turn_on")
            {
                Assert(req.Headers.Authorization?.Parameter=="test-fixture"&&j.GetProperty("entity_id").GetString()=="light.sala");
                if(j.TryGetProperty("rgb_color",out var rgb))Assert(rgb[2].GetInt32()==50&&!j.TryGetProperty("color_temp_kelvin",out _));
                result="[]";
            }
            else if(req.RequestUri.AbsolutePath=="/api/conversation/process")
            {
                Assert(j.GetProperty("language").GetString()=="es");
                result="""{"response":{"speech":{"plain":{"speech":"OK"}}}}""";
            }
            else
            {
                Assert(req.RequestUri.AbsolutePath=="/api/webhook/test" && req.Headers.Authorization==null);
                result="""{"success":true}""";
                switch(j.GetProperty("type").GetString())
                {
                    case "fire_event":Assert(j.GetProperty("data").GetProperty("event_type").GetString()=="mobile_app_notification_action");break;
                    case "update_registration":
                        Assert(j.GetProperty("data").GetProperty("app_data").GetProperty("push_websocket_channel").GetBoolean());break;
                    case "register_sensor":Count++;break;
                    case "update_sensor_states":
                        Assert(j.GetProperty("data")[1].GetProperty("type").GetString()=="binary_sensor");
                        result="""{"ac":{"success":true},"battery":{"success":true}}""";break;
                    case "update_location":Locations++;break;
                    default:throw new Exception();
                }
            }
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(result)};
        }
    }
}
