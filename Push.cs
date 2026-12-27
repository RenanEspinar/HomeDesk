using System;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace HomeDesk;

record Notice(string Title,string Message,string Command)
{
    public string Argument {get;private set;}="";
    public string Tag {get;private set;}="";
    public string ImageEntity {get;private set;}="";
    public record Choice(string Id,string Caption);
    public System.Collections.Generic.List<Choice> Buttons {get;}=new();
    public bool Allowed(bool audio,bool sessionLock)=>Command switch
    {
        "volume_up" or "volume_down" or "mute_toggle" => audio,
        "lock" => sessionLock,
        _ => false
    };
    static string Field(JsonElement e,string name)=>e.ValueKind==JsonValueKind.Object &&
        e.TryGetProperty(name,out var x) && x.ValueKind==JsonValueKind.String ? x.GetString()! : "";
    static string ArgumentOf(JsonElement obj)
    {
        if(!obj.TryGetProperty("value",out var v))return "";
        return Clip(v.ValueKind==JsonValueKind.String?v.GetString()!:v.ToString(),400);
    }
    static string Clip(string s,int max)=>s.Length<=max?s:s[..max]+"…";
    public static Notice? Parse(JsonElement e)
    {
        if(Field(e,"type")!="event" || !e.TryGetProperty("id",out var id) ||
           id.ValueKind!=JsonValueKind.Number || !id.TryGetInt32(out var n) || n!=1 ||
           !e.TryGetProperty("event",out var body))return null;
        var msg=Field(body,"message");
        if(string.IsNullOrWhiteSpace(msg))return null;
        if(msg=="homedesk" && body.TryGetProperty("data",out var d) && d.ValueKind==JsonValueKind.Object &&
            d.TryGetProperty("homedesk_command",out _))
        {
            var command=Field(d,"homedesk_command");
            return command.Length is >0 and <=24 ? new Notice("","",command){Argument=ArgumentOf(d)} : null;
        }
        var notice=new Notice(Clip(Field(body,"title"),80),Clip(msg,420),"");
        if(body.TryGetProperty("data",out var extra)&&extra.ValueKind==JsonValueKind.Object &&
           extra.TryGetProperty("actions",out var actions)&&actions.ValueKind==JsonValueKind.Array)
            foreach(var item in actions.EnumerateArray())
            {
                var action=Field(item,"action");
                var caption=Field(item,"title");
                if(System.Text.RegularExpressions.Regex.IsMatch(action,@"\A[a-zA-Z0-9_.:-]{1,80}\z") &&
                    caption.Length>0 && action!="URI")
                    notice.Buttons.Add(new(action,Clip(caption,26)));
                if(notice.Buttons.Count==3)break;
            }
        if(body.TryGetProperty("data",out var imageData)){notice.ImageEntity=Field(imageData,"homedesk_camera");notice.Tag=Clip(Field(imageData,"tag"),80);}
        return notice;
    }
}

static class Push
{
    internal static async Task<JsonElement> Receive(WebSocket socket,CancellationToken ct,bool waitForEvent=false)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        if(!waitForEvent)timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var bytes=new MemoryStream();
        var buffer=new byte[4096];
        while(true)
        {
            var frame=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),timeout.Token);
            if(frame.MessageType!=WebSocketMessageType.Text || bytes.Length+frame.Count>65536)
                throw new IOException();
            bytes.Write(buffer,0,frame.Count);
            if(frame.EndOfMessage)return JsonSerializer.Deserialize<JsonElement>(bytes.ToArray());
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
        }
    }
    internal static Task Send(WebSocket ws,object value,CancellationToken ct)=>
        ws.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(value)),WebSocketMessageType.Text,true,ct);
    internal static async Task Subscribe(WebSocket socket,string token,string hook,CancellationToken ct)
    {
        if((await Receive(socket,ct)).GetProperty("type").GetString()!="auth_required")throw new IOException();
        await Send(socket,new{type="auth",access_token=token},ct);
        if((await Receive(socket,ct)).GetProperty("type").GetString()!="auth_ok")throw new UnauthorizedAccessException();
        await Send(socket,new{id=1,type="mobile_app/push_notification_channel",webhook_id=hook,support_confirm=false},ct);
        var response=await Receive(socket,ct);
        if(response.GetProperty("type").GetString()!="result" || response.GetProperty("id").GetInt32()!=1 ||
            !response.GetProperty("success").GetBoolean())throw new UnauthorizedAccessException();
    }
    public static async Task Listen(Settings cfg,string token,Action ready,Action<Notice> deliver,Action<string> status,CancellationToken ct)
    {
        var url=new UriBuilder(cfg.Address){Path="/api/websocket"};
        url.Scheme=url.Scheme=="https"?"wss":"ws";
        int retry=5;
        while(!ct.IsCancellationRequested)
        {
            try
            {
                using var socket=new ClientWebSocket();
                using var http=new HttpMessageInvoker(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false});
                socket.Options.KeepAliveInterval=TimeSpan.FromSeconds(25);
                socket.Options.KeepAliveTimeout=TimeSpan.FromSeconds(12);
                using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(25));
                    await socket.ConnectAsync(url.Uri,http,deadline.Token);
                    await Subscribe(socket,token,cfg.Hook,deadline.Token);
                }
                ct.ThrowIfCancellationRequested();
                ready();retry=5;
                while(!ct.IsCancellationRequested)
                {
                    var e=await Receive(socket,ct,true);
                    ct.ThrowIfCancellationRequested();
                    if(Notice.Parse(e) is {} notice)deliver(notice);
                }
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
            catch(UnauthorizedAccessException)
            {
                if(!ct.IsCancellationRequested)status("Acceso rechazado. Desconectá y usá un token del mismo usuario.");
                return;
            }
            catch
            {
                if(ct.IsCancellationRequested)return;
                status($"Sin conexión · reintento en {retry} s");
                try{await Task.Delay(TimeSpan.FromSeconds(retry),ct);}catch(OperationCanceledException){return;}
                retry=Math.Min(60,retry*2);
            }
        }
    }
}
