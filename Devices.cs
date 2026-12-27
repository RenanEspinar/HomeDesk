using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using System.Net.Http;
using Microsoft.Win32;

namespace HomeDesk;

class Options
{
    public Plus Plus {get;set;}=new();
    public bool Network {get;set;}
    public bool Foreground {get;set;}
    public bool Gaming {get;set;}
    public bool History {get;set;}
    public bool Pictures {get;set;}
    public bool Deck {get;set;}
    public bool AutoInstall {get;set;}
    public List<Rule> Rules {get;set;}=new();
    public bool Media {get;set;}
    public bool Monitor {get;set;}
    public bool Power {get;set;}
    public bool Hardware {get;set;}
    public bool Privacy {get;set;}
    public bool AutoCamera {get;set;}
    public bool Hello {get;set;}
    public bool Hotkey {get;set;}
    public string Camera {get;set;}="";
    public string Trigger {get;set;}="";
    public string Favorites {get;set;}="";
    public string UpdateKey {get;set;}="";
    public void ClearRemote(){Media=Monitor=Power=AutoCamera=false;Plus.Revoke();}
    public static bool Valid(string id)=>Regex.IsMatch(id,@"\A[a-z_]+\.[a-z0-9_]{1,100}\z");
    public static string[] Entities(string s)=>s.Split(new[]{',',' ','\n','\r',';'},StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Distinct().ToArray();
    public static bool CanToggle(string id)=>Valid(id)&&id.Split('.')[0] is "switch" or "light" or "fan" or "input_boolean";
    public static bool Triggered(string? from,string? to)=>from=="off" && to=="on";
    public bool Allows(string cmd)=>cmd switch{
        "play_pause" or "next" or "previous" or "stop"=>Media,
        "monitor_off"=>Monitor,
        "camera"=>AutoCamera && Camera!="",
        "shutdown" or "restart" or "sleep"=>Power,
        _=>false
    };
}

partial class HomeAssistant
{
    public Task Answer(string id,CancellationToken ct)=>Webhook("fire_event",new{
        event_type="mobile_app_notification_action",event_data=new{action=id,device_id=config.Id,device_name=config.Name}
    },ct);
    public async Task<string> State(string id,CancellationToken ct,bool raw=false)
    {
        if(!Options.Valid(id)||config.PushToken=="")throw new ArgumentException();
        using var req=new HttpRequestMessage(HttpMethod.Get,new Uri(new Uri(config.Address),"/api/states/"+id));
        req.Headers.Authorization=new("Bearer",config.PushToken);
        using var res=await client.SendAsync(req,ct);
        res.EnsureSuccessStatusCode();
        using var card=JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
        var root=card.RootElement;
        var state=root.GetProperty("state").GetString()??"?";
        if(!raw&&root.TryGetProperty("attributes",out var attrs)&&attrs.TryGetProperty("unit_of_measurement",out var unit))
            state+=" "+unit.GetString();
        return state.Length>60?state[..60]+"…":state;
    }
    public async Task Toggle(string id,CancellationToken ct,bool shortcut=false)
    {
        if(!Options.CanToggle(id)||config.PushToken==""||!(shortcut?config.Extra.Plus.Keys.Any(x=>x.Entity==id):Options.Entities(config.Extra.Favorites).Contains(id)))
            throw new ArgumentException();
        using var req=new HttpRequestMessage(HttpMethod.Post,new Uri(new Uri(config.Address),"/api/services/"+id.Split('.')[0]+"/toggle"));
        req.Headers.Authorization=new("Bearer",config.PushToken);
        req.Content=System.Net.Http.Json.JsonContent.Create(new{entity_id=id});
        using var res=await client.SendAsync(req,ct);
        res.EnsureSuccessStatusCode();
    }
}

static class ExtraSensors
{
    // Read usage timestamps only. Neither streams nor application names leave the PC.
    static bool? InUse(string device)
    {
        try
        {
            using var root=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\"+device);
            if(root==null)return null;
            bool seen=false;
            foreach(var name in root.GetSubKeyNames())
            {
                using var group=root.OpenSubKey(name);
                if(group==null)continue;
                if(name=="NonPackaged")
                {
                    foreach(var child in group.GetSubKeyNames())
                    {
                        using var item=group.OpenSubKey(child);
                        if(Active(item,ref seen))return true;
                    }
                }
                else if(Active(group,ref seen))return true;
            }
            return seen?false:null;
        }
        catch{return null;}
    }
    static bool Active(RegistryKey? key,ref bool seen)
    {
        if(key?.GetValue("LastUsedTimeStart") is long start && start>0 && key.GetValue("LastUsedTimeStop") is long stop)
        {seen=true;return stop==0||start>stop;}
        return false;
    }
    public static List<Reading> Read(bool hardware,bool privacy)
    {
        var data=new List<Reading>();
        if(privacy)
        {
            if(InUse("microphone") is bool mic)data.Add(new("mic","Micrófono en uso",mic,"microphone"));
            if(InUse("webcam") is bool cam)data.Add(new("cam","Cámara en uso",cam,"webcam"));
        }
        if(!hardware)return data;
        try
        {
            using var query=new ManagementObjectSearcher("SELECT Name,UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine");
            using var engines=query.Get();
            var totals=new Dictionary<string,double>();
            foreach(ManagementObject row in engines)
            {
                string label=row["Name"]?.ToString()??"";
                int offset=label.IndexOf("luid_",StringComparison.Ordinal);
                if(offset<0 || row["UtilizationPercentage"]==null)continue;
                string key=label[offset..];
                totals[key]=totals.GetValueOrDefault(key)+Convert.ToDouble(row["UtilizationPercentage"]);
            }
            if(totals.Count>0)data.Add(new("gpu","GPU · motor más activo",Math.Clamp(totals.Values.Max(),0,100),"expansion-card","%"));
        }
        catch(ManagementException){}catch(UnauthorizedAccessException){}
        catch(Exception){}
        try
        {
            using var query=new ManagementObjectSearcher(@"root\LibreHardwareMonitor","SELECT Name,Value,Parent FROM Sensor WHERE SensorType='Temperature'");
            using var temperatures=query.Get();
            var peaks=new Dictionary<string,double>();
            foreach(ManagementObject row in temperatures)
            {
                var parent=row["Parent"]?.ToString()??"";
                var kind=parent.Contains("gpu",StringComparison.OrdinalIgnoreCase)?"gpu":parent.Contains("cpu",StringComparison.OrdinalIgnoreCase)?"cpu":"";
                if(kind==""||row["Value"]==null)continue;
                double c=Convert.ToDouble(row["Value"]);
                if(c is >-40 and <160)peaks[kind]=Math.Max(peaks.GetValueOrDefault(kind,-40),c);
            }
            foreach(var p in peaks)data.Add(new(p.Key+"_temperature",p.Key.ToUpperInvariant()+" · temperatura máx.",Math.Round(p.Value,1),"thermometer","°C","temperature"));
        }
        catch(Exception){}
        return data;
    }
}
