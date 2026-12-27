using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace HomeDesk;

record Rule(string Source,string Match,string Action,string Target)
{
    public string Condition {get;init;}="";
    public string Required {get;init;}="on";
    public int Cooldown {get;init;}=30;
    static bool Number(string v,out double n)=>double.TryParse(v,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out n)&&double.IsFinite(n);
    internal bool Valid()=> (Options.Valid(Source)||Source is "@app" or "@full" or "@ac" or "@time" or "@lock" or "@display") &&
        (Source!="@time"||TimeOnly.TryParseExact(Match,"HH:mm",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _)) &&
        (Condition==""||Options.Valid(Condition)&&Required.Length is >0 and <=80) && Cooldown is >=1 and <=86400 &&
        (!(Match.StartsWith(">")||Match.StartsWith("<"))||Number(Match[1..],out _)) &&
        Match.Length is >0 and <=80 && Action switch{
            "Avisar"=>Target.Length is >0 and <=180,
            "Cámara"=>Target=="",
            "Encender" or "Apagar"=>Options.CanToggle(Target),
            "Escena"=>Target.StartsWith("scene.")&&Options.Valid(Target),
            _=>false
        };
    internal bool Fires(string? old,string next)
    {
        if(old is null or "unknown" or "unavailable" || next is "unknown" or "unavailable")return false;
        if(Match.StartsWith(">")||Match.StartsWith("<"))
        {
            if(!Number(old,out var before)||!Number(next,out var after)||!Number(Match[1..],out var limit))return false;
            return Match[0]=='>'?before<=limit&&after>limit:before>=limit&&after<limit;
        }
        return !old.Equals(Match,StringComparison.OrdinalIgnoreCase)&&next.Equals(Match,StringComparison.OrdinalIgnoreCase);
    }
}
partial class HomeAssistant
{
    async Task<JsonElement> Call(string endpoint,object? data,CancellationToken ct)
    {
        if(config.PushToken=="")throw new InvalidOperationException();
        using var req=new HttpRequestMessage(data==null?HttpMethod.Get:HttpMethod.Post,new Uri(new Uri(config.Address),"/api/"+endpoint));
        req.Headers.Authorization=new("Bearer",config.PushToken);
        if(data!=null)req.Content=JsonContent.Create(data,options:Json);
        using var res=await client.SendAsync(req,ct);
        res.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<JsonElement>(await res.Content.ReadAsByteArrayAsync(ct));
    }
    public Task SetDevice(Rule rule,CancellationToken ct)
    {
        if(!rule.Valid()||rule.Action is not ("Encender" or "Apagar" or "Escena"))throw new ArgumentException();
        var id=rule.Target;
        return Call("services/"+id.Split('.')[0]+(rule.Action=="Apagar"?"/turn_off":"/turn_on"),new{entity_id=id},ct);
    }
    public Task Light(string id,int brightness,string mode,int a,int b,int c,int kelvin,CancellationToken ct)
    {
        if(!id.StartsWith("light.")||!Options.Valid(id))throw new ArgumentException();
        if(brightness is <0 or >100 || a is <0 or >255 || b is <0 or >255 || c is <0 or >255 || kelvin is <1500 or >10000)
            throw new ArgumentOutOfRangeException();
        if(brightness==0)return Call("services/light/turn_off",new{entity_id=id},ct);
        return Call("services/light/turn_on",new{entity_id=id,brightness_pct=brightness,
            rgb_color=mode=="RGB"?new[]{a,b,c}:null,color_temp_kelvin=mode=="Blanco"?(int?)kelvin:null},ct);
    }
    public async Task<string> Converse(string text,CancellationToken ct)
    {
        var response=await Call("conversation/process",new{text,language="es"},ct);
        return response.GetProperty("response").GetProperty("speech").GetProperty("plain").GetProperty("speech").GetString()??"Sin respuesta";
    }
    public async Task<byte[]> Thumbnail(string id,CancellationToken ct)
    {
        if(!Options.Valid(id)||id!=config.Extra.Camera||!id.StartsWith("camera.")||config.PushToken=="")throw new ArgumentException();
        using var req=new HttpRequestMessage(HttpMethod.Get,new Uri(new Uri(config.Address),"/api/camera_proxy/"+id));
        req.Headers.Authorization=new("Bearer",config.PushToken);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(8000);
        using var res=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        res.EnsureSuccessStatusCode();
        await res.Content.LoadIntoBufferAsync(Limit,timeout.Token);
        var src=Decode(await res.Content.ReadAsByteArrayAsync(timeout.Token));
        var jpeg=new JpegBitmapEncoder{QualityLevel=60};
        jpeg.Frames.Add(BitmapFrame.Create(src));
        using var buf=new MemoryStream();jpeg.Save(buf);
        return buf.Length<=300000?buf.ToArray():Array.Empty<byte>();
    }
}
