using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Net.WebSockets;
using System.Net.Http;
using System.Text.Json;
using System.Globalization;
using System.Speech.Synthesis;
using Windows.Media.Control;
using NAudio.CoreAudioApi;
using MQTTnet;
using MQTTnet.Client;

namespace HomeDesk;

[ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig
{
    void Mix();void Format();void Reset();void SetFormat();void Period();
    void SetPeriod();void Share();void SetShare();void Property();void SetProperty();
    [PreserveSig]int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id,int role);
}
static class Music
{
    public static string[] Outputs()
    {
        using var list=new MMDeviceEnumerator();
        return list.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).Select(x=>{
            using(x)return x.FriendlyName;
        }).Distinct().ToArray();
    }
    public static void Audio(string cmd,string value)
    {
        using var list=new MMDeviceEnumerator();
        if(cmd=="source")
        {
            using var output=list.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).First(x=>x.FriendlyName==value);
            var policy=(IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"),true)!)!;
            foreach(var r in new[]{0,1})Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(output.ID,r));
            return;
        }
        using var device=list.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        if(cmd=="volume"&&float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out float level)&&level is >=0 and <=1)
            device.AudioEndpointVolume.MasterVolumeLevelScalar=level;
        else if(cmd=="mute"&&bool.TryParse(value,out bool mute))device.AudioEndpointVolume.Mute=mute;
    }
    public static async Task<object> Read(bool outputs)
    {
        string title="",artist="",state="idle",source="";
        string[] devices=Array.Empty<string>();float volume=0;bool muted=false;
        try
        {
            var session=(await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetCurrentSession();
            if(session!=null)
            {
                var info=await session.TryGetMediaPropertiesAsync();
                title=info.Title;artist=info.Artist;
                state=session.GetPlaybackInfo().PlaybackStatus switch{
                    GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing=>"playing",
                    GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused=>"paused",_=>"idle"};
            }
        }catch{}
        try
        {
            using var list=new MMDeviceEnumerator();
            using var dev=list.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            volume=dev.AudioEndpointVolume.MasterVolumeLevelScalar;muted=dev.AudioEndpointVolume.Mute;
            if(outputs){source=dev.FriendlyName;devices=Outputs();}
        }catch{}
        return new {state,title,artist,source,devices,volume,muted};
    }
}

sealed class MusicLink:IDisposable
{
    ClientWebSocket? socket;
    HttpMessageInvoker? transport;
    IMqttClient? mqtt;
    int seq;
    internal static string Key(Settings cfg)=>"homedesk_"+cfg.Id[..10];
    public void Dispose()
    {
        socket?.Dispose();socket=null;
        transport?.Dispose();transport=null;
        mqtt?.Dispose();mqtt=null;
    }
    public async Task<string> Publish(Settings cfg,object sample,CancellationToken ct)
    {
        string key=Key(cfg);
        var prefs=cfg.Extra.Plus;
        if(prefs.Broker!="" && Uri.CheckHostName(prefs.Broker)!=UriHostNameType.Unknown)
        {
            try
            {
                using var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct);
                cancel.CancelAfter(4500);
                mqtt??=new MqttFactory().CreateMqttClient();
                if(!mqtt.IsConnected)
                {
                    var opts=new MqttClientOptionsBuilder().WithTcpServer(prefs.Broker,8883).WithTlsOptions(x=>x.UseTls())
                        .WithClientId(key).WithCredentials(prefs.User,prefs.Password).Build();
                    var result=await mqtt.ConnectAsync(opts,cancel.Token);
                    if(result.ResultCode!=MqttClientConnectResultCode.Success)throw new InvalidOperationException();
                }
                var sent=await mqtt.PublishAsync(new MqttApplicationMessageBuilder().WithTopic("homedesk/"+key+"/state")
                    .WithPayload(JsonSerializer.Serialize(sample)).WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce).Build(),cancel.Token);
                if((int)sent.ReasonCode==0)return "MQTT";
            }
            catch{mqtt?.Dispose();mqtt=null;}
        }
        ct.ThrowIfCancellationRequested();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(12000);var token=timeout.Token;
        try
        {
            if(socket?.State!=WebSocketState.Open)
            {
                socket?.Dispose();transport?.Dispose();
                socket=new ClientWebSocket();
                var uri=new UriBuilder(cfg.Address){Path="/api/websocket"};
                uri.Scheme=uri.Scheme=="https"?"wss":"ws";
                transport=new HttpMessageInvoker(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false});
                await socket.ConnectAsync(uri.Uri,transport,token);
                if((await Push.Receive(socket,token)).GetProperty("type").GetString()!="auth_required")throw new InvalidOperationException();
                await Push.Send(socket,new{type="auth",access_token=cfg.PushToken},token);
                if((await Push.Receive(socket,token)).GetProperty("type").GetString()!="auth_ok")throw new UnauthorizedAccessException();
            }
            await Push.Send(socket,new{id=++seq,type="call_service",domain="script",service=key,service_data=new{sample}},token);
            var result=await Push.Receive(socket,token);
            if(!result.GetProperty("success").GetBoolean())throw new InvalidOperationException();
            return "WebSocket";
        }catch{socket?.Dispose();socket=null;throw;}
    }

    public static string Package(Settings cfg)
    {
        var key=Key(cfg);
        string target=cfg.Extra.Plus.Notify;
        if(!Options.Valid(target)||!target.StartsWith("notify.mobile_app_"))throw new ArgumentException();
        string commands="";
        foreach(var (service,cmd,arg) in new[]{
            ("media_play","play",""),("media_pause","pause",""),("media_stop","stop",""),
            ("media_next_track","next",""),("media_previous_track","previous",""),
            ("volume_set","volume","volume_level"),("volume_mute","mute","is_volume_muted"),("select_source","source","source")})
        {
            commands+="      "+service+":\n        action: "+target+"\n        data:\n          message: homedesk\n          data:\n            homedesk_command: "+cmd+"\n";
            if(arg!="")commands+="            value: \"{{ "+arg+" }}\"\n";
        }
        var trigger=cfg.Extra.Plus.Broker==""?"":"      - trigger: mqtt\n        topic: homedesk/"+key+"/state\n";
        return ("script:\n  "+key+":\n    sequence:\n      - event: "+key+"\n        event_data:\n          sample: \"{{ sample }}\"\n"+
            "template:\n  - triggers:\n      - trigger: event\n        event_type: "+key+"\n"+trigger+
            "    actions:\n      - variables:\n          s: \"{{ trigger.payload_json if trigger.platform == 'mqtt' else trigger.event.data.sample }}\"\n"+
            "    sensor:\n      - name: "+key+"_status\n        unique_id: "+key+"_status\n        state: \"{{ s.state }}\"\n        attributes:\n"+
            string.Concat(new[]{"title","artist","volume","muted","source","devices"}.Select(v=>"          "+v+": \"{{ s."+v+" }}\"\n"))+
            "media_player:\n  - platform: universal\n    name: "+key+"\n    unique_id: "+key+"_player\n    commands:\n"+commands+
            "    attributes:\n"+string.Concat(new[]{("state",""),("media_title","title"),("media_artist","artist"),("volume_level","volume"),("is_volume_muted","muted"),("source","source"),("source_list","devices")}.Select(v=>"      "+v.Item1+": sensor."+key+"_status"+(v.Item2==""?"":"|"+v.Item2)+"\n")) );
    }
}
public partial class Desk
{
    MusicLink link=new();
    SpeechSynthesizer? speaker;
    bool sending;
    long lastMusic=-15000,lastSpeech=-3000;
    string route="Sin publicar";
    void ResetMusic(){link.Dispose();link=new();route="Sin publicar";lastMusic=-15000;}
    async Task PublishMedia()
    {
        if(sending||!Extra.ShareMedia||channel==null||cfg.PushToken==""||Environment.TickCount64-lastMusic<15000)return;
        sending=true;lastMusic=Environment.TickCount64;
        var ct=channel.Token;var current=link;
        try
        {
            var sample=await Music.Read(Extra.Source);
            if(current==link&&!ct.IsCancellationRequested)route=await current.Publish(cfg,sample,ct);
        }
        catch{route="Sin conexión. Revisá el paquete de Home Assistant.";}
        finally{sending=false;}
    }
    bool HandlePlus(Notice n)
    {
        try
        {
            if(n.Command=="tts"&&Extra.Tts&&n.Argument.Trim()!=""&&DesktopActive()&&!Muted())
            {
                if(Environment.TickCount64-lastSpeech<3000)return true;
                lastSpeech=Environment.TickCount64;
                speaker??=new SpeechSynthesizer();speaker.SpeakAsyncCancelAll();speaker.SpeakAsync(n.Argument);return true;
            }
            if((n.Command=="source"&&Extra.Source)||((n.Command=="volume"||n.Command=="mute")&&cfg.Audio))
            {Music.Audio(n.Command,n.Argument);lastMusic=-15000;return true;}
            if((n.Command=="play"||n.Command=="pause")&&cfg.Extra.Media)
            {_=SetPlayback(n.Command=="play");return true;}
            if((n.Command=="launch"||n.Command=="close")&&Extra.Programs)
            {LocalProgram(n.Command,n.Argument);return true;}
        }catch{Status.Text="Windows rechazó la acción solicitada.";return true;}
        return false;
    }
    async Task SetPlayback(bool play)
    {
        try
        {
            var s=(await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetCurrentSession();
            if(s==null||!cfg.Extra.Media)return;
            if(play)await s.TryPlayAsync();else await s.TryPauseAsync();
        }catch{Status.Text="No se pudo controlar la sesión multimedia.";}
    }
}
