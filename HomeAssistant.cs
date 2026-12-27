using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace HomeDesk;

class Settings
{
    public static readonly string Folder=Array.IndexOf(Environment.GetCommandLineArgs(),"--self-test")>=0
        ?Directory.CreateTempSubdirectory("HomeDesk-check-").FullName:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HomeDesk");
    public static int Slot {get;}=CurrentSlot();
    static int CurrentSlot()
    {
        var path=Path.Combine(Folder,"active");
        return File.Exists(path)&&int.TryParse(File.ReadAllText(path),out int n)&&n is >=1 and <=6?n:1;
    }
    public static string Profile(int slot)=>Path.Combine(Folder,slot==1?"device.dat":$"device-{slot}.dat");
    public static void Select(int slot)
    {
        if(slot is <1 or >6)throw new ArgumentOutOfRangeException();
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder,"active"),slot.ToString());
    }
    public bool DashboardFirst {get;set;}=true;
    public bool RememberDashboard {get;set;}=true;
    public bool FullDashboard {get;set;}
    public string DashboardPath {get;set;}="";
    public string Address {get;set;}="";
    public string Name {get;set;}=Environment.MachineName;
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Hook {get;set;}="";
    public string PushToken {get;set;}="";
    public bool Audio {get;set;}
    public bool Lock {get;set;}
    public Options Extra {get;set;}=new();
    public bool Location {get;set;}
    public HashSet<string> Registered {get;set;}=new();
    public void Save()=>SaveSlot(Slot);
    internal void SaveSlot(int slot)
    {
        string FileName=Profile(slot);
        Directory.CreateDirectory(Folder);
        var cipher=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this),null,DataProtectionScope.CurrentUser);
        File.WriteAllBytes(FileName+".tmp",cipher);
        File.Move(FileName+".tmp",FileName,true);
    }
    public static Settings Load()=>LoadSlot(Slot);
    public static Settings LoadSlot(int slot)=>File.Exists(Profile(slot))
        ? JsonSerializer.Deserialize<Settings>(ProtectedData.Unprotect(File.ReadAllBytes(Profile(slot)),null,DataProtectionScope.CurrentUser))!
        : new Settings();
}

partial class HomeAssistant(Settings config, HttpMessageHandler? transport=null) : IDisposable
{
    readonly HttpClient client=new(transport??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(15)};
    static readonly JsonSerializerOptions Json=new(){DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull};
    public static Uri Validate(string url,bool lan)
    {
        if(!Uri.TryCreate(url.Trim(),UriKind.Absolute,out var u) || u.UserInfo!="" || u.Query!="" || u.Fragment!="" || u.AbsolutePath!="/")
            throw new ArgumentException("Usá solo la dirección base del servidor, sin rutas ni credenciales.");
        if(u.Scheme=="https") return u;
        if(lan && u.Scheme=="http" && IPAddress.TryParse(u.Host,out var ip) && ip.GetAddressBytes() is [var a,var b,_,_] &&
            (a==10 || a==127 || (a==192 && b==168) || (a==172 && b>=16 && b<=31))) return u;
        throw new ArgumentException("Se requiere HTTPS o una IPv4 privada con HTTP local habilitado.");
    }
    public static bool SameOrigin(Uri origin,string target)=>Uri.TryCreate(target,UriKind.Absolute,out var dest)
        && dest.UserInfo=="" && origin.GetLeftPart(UriPartial.Authority)==dest.GetLeftPart(UriPartial.Authority);
    async Task<JsonElement> Send(string path,object body,CancellationToken ct,string? token=null)
    {
        using var req=new HttpRequestMessage(HttpMethod.Post,new Uri(new Uri(config.Address),path));
        if(token!=null) req.Headers.Authorization=new("Bearer",token);
        req.Content=JsonContent.Create(body,options:Json);
        using var res=await client.SendAsync(req,ct);
        if(!res.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)res.StatusCode}. Revisá el servidor, Mobile App y las credenciales.");
        var raw=await res.Content.ReadAsStringAsync(ct);
        var data=JsonSerializer.Deserialize<JsonElement>(string.IsNullOrWhiteSpace(raw)?"{}":raw);
        if(data.ValueKind!=JsonValueKind.Object || (data.TryGetProperty("success",out var ok)&&ok.ValueKind==JsonValueKind.False))
            throw new InvalidOperationException("Home Assistant rechazó la solicitud.");
        return data;
    }
    public async Task Pair(string token,CancellationToken ct)
    {
        var d=await Send("/api/mobile_app/registrations",new {
            app_id="io.renanespinar.homedesk",app_name="HomeDesk",app_version="0.7.0",
            device_id=config.Id,device_name=config.Name,manufacturer="HomeDesk",model="PC x64",
            os_name="Windows",os_version=Environment.OSVersion.Version.ToString(),supports_encryption=false
        },ct,token);
        if(!d.TryGetProperty("webhook_id",out var hook)||string.IsNullOrWhiteSpace(hook.GetString()))
            throw new InvalidOperationException("No se recibió un webhook válido.");
        config.Hook=hook.GetString()!;
    }
    Task<JsonElement> Webhook(string type,object data,CancellationToken ct)=>
        Send("/api/webhook/"+Uri.EscapeDataString(config.Hook),new {type,data},ct);
    public Task EnablePush(CancellationToken ct)=>Webhook("update_registration",new {
        app_version="0.7.0",device_name=config.Name,manufacturer="HomeDesk",model="PC x64",
        os_version=Environment.OSVersion.Version.ToString(),app_data=new {push_websocket_channel=true}
    },ct);
    public Task Locate(object position,CancellationToken ct)=>Webhook("update_location",position,ct);
    public async Task Sync(List<Reading> readings,Action save,CancellationToken ct)
    {
        foreach(var r in readings.Where(x=>!config.Registered.Contains(x.Id)))
        {
            var a=await Webhook("register_sensor",r.Registration,ct);
            if(!a.TryGetProperty("success",out var ok)||ok.ValueKind!=JsonValueKind.True)
                throw new InvalidOperationException("Registro pendiente. Se reintentará.");
            config.Registered.Add(r.Id);
            save();
        }
        var states=await Webhook("update_sensor_states",readings.Select(r=>r.Update).ToArray(),ct);
        var missing=false;
        foreach(var r in readings)
        {
            if(!states.TryGetProperty(r.Id,out var item)||!item.TryGetProperty("success",out var success)||success.ValueKind!=JsonValueKind.True)
            {
                config.Registered.Remove(r.Id);
                missing=true;
            }
        }
        if(missing){save();throw new InvalidOperationException("Faltan entidades. Reintento en 60 s.");}
    }
    public void Dispose()=>client.Dispose();
}
