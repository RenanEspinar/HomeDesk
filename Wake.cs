using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace HomeDesk;

internal record WakeAdapter(string Name,string Description,string Kind,string Mac,string Host,int Prefix,string Magic,bool Up)
{
    public override string ToString() => $"{Kind}   ·   {Name}   ·   {(Up?"En línea":"Desconectado")}   ·   {(Host==""?"Sin IPv4":Host)}";
}
internal record WakeReport(WakeAdapter[] Cards,string Sleep,string Armed,string Capable,string Last);
internal static class Wake
{
    internal static string Broadcast(string address,int prefix)
    {
        if(!IPAddress.TryParse(address,out var ip)||ip.AddressFamily!=AddressFamily.InterNetwork||ip.ToString()!=address||prefix is <8 or >30)return "";
        var b=ip.GetAddressBytes();
        if(!(b[0]==10&&prefix>=8||b[0]==172&&b[1] is >=16 and <=31&&prefix>=12||b[0]==192&&b[1]==168&&prefix>=16))return "";
        var network=(byte[])b.Clone();
        for(int bit=prefix;bit<32;bit++)
        {
            int mask=128>>(bit%8);
            b[bit/8]|=(byte)mask;
            network[bit/8]&=(byte)~mask;
        }
        return ip.Equals(new IPAddress(network))||ip.Equals(new IPAddress(b))?"":new IPAddress(b).ToString();
    }
    static Dictionary<string,string> Driver()
    {
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var q=new ManagementObjectSearcher(@"root\StandardCimv2","SELECT Name,WakeOnMagicPacket FROM MSFT_NetAdapterPowerManagementSettingData");
            q.Options.Timeout=TimeSpan.FromSeconds(4);
            using var rows=q.Get();
            foreach(ManagementObject item in rows)
            using(item)
            {
                if(item["Name"] is string name && item["WakeOnMagicPacket"] is {} raw)
                    result[name]=Convert.ToInt32(raw) switch{0=>"No admitido",1=>"Desactivado",2=>"Activado",_=>"Sin datos"};
            }
        }catch{}
        return result;
    }
    static string RegistryMagic(string id)
    {
        try
        {
            using var root=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}");
            if(root!=null)foreach(var key in root.GetSubKeyNames().Where(k=>Regex.IsMatch(k,"^[0-9]{4}$")))
            {
                using var nic=root.OpenSubKey(key);
                if(string.Equals(nic?.GetValue("NetCfgInstanceId") as string,id,StringComparison.OrdinalIgnoreCase))
                    return nic?.GetValue("*WakeOnMagicPacket")?.ToString() switch{"1"=>"Activado en el registro","0"=>"Desactivado en el registro",_=>"Sin datos"};
            }
        }catch{}
        return "Sin datos";
    }
    internal static WakeAdapter[] Cards()
    {
        var data=Driver();
        var result=new List<WakeAdapter>();
        foreach(var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            try
            {
                bool wifi=n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211;
                if(!wifi && n.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT))continue;
                var mac=BitConverter.ToString(n.GetPhysicalAddress().GetAddressBytes()).Replace('-',':');
                var ips=n.GetIPProperties().UnicastAddresses.Where(x=>x.Address.AddressFamily==AddressFamily.InterNetwork).ToArray();
                string magic=data.TryGetValue(n.Name,out var state)?state:RegistryMagic(n.Id);
                foreach(var x in ips.DefaultIfEmpty())
                    result.Add(new(n.Name,n.Description,wifi?"Wi-Fi · WoWLAN":"Ethernet · WoL",mac,x?.Address.ToString()??"",x?.PrefixLength??0,magic,n.OperationalStatus==OperationalStatus.Up));
            }catch(NetworkInformationException){}
        }
        return result.OrderByDescending(a=>a.Up&&Broadcast(a.Host,a.Prefix)!="").ThenByDescending(a=>a.Up).ToArray();
    }
    static async Task<string> Power(string args)
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var encoding=Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            using var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"powercfg.exe"),args)
            {UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=encoding,CreateNoWindow=true})!;
            var output=p.StandardOutput.ReadToEndAsync();
            var err=p.StandardError.ReadToEndAsync();
            try{await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(6));}
            catch(TimeoutException){p.Kill();return "";}
            await err;
            return p.ExitCode==0?(await output).Trim():"";
        }catch{return "";}
    }
    internal static async Task<WakeReport> Inspect()
    {
        var cards=Task.Run(Cards);
        var results=await Task.WhenAll(Power("/a"),Power("/devicequery wake_armed"),Power("/devicequery wake_programmable"),Power("/lastwake"));
        return new(await cards,results[0],results[1],results[2],results[3]);
    }
    internal static string Match(string devices,string name)
        =>string.IsNullOrWhiteSpace(devices)?"Sin datos":devices.Split('\n').Any(x=>string.Equals(x.Trim(),name,StringComparison.OrdinalIgnoreCase))?"Sí":"No figura";
    internal static string Package(Settings cfg,WakeAdapter card,string notify)
    {
        var broadcast=Broadcast(card.Host,card.Prefix);
        if(!card.Up||broadcast==""||!Regex.IsMatch(card.Mac,@"\A[0-9A-F][02468ACE](:[0-9A-F]{2}){5}\z")||card.Mac=="00:00:00:00:00:00")
            throw new ArgumentException("Elegí una interfaz conectada con MAC e IPv4 privada válidas.");
        if(notify!=""&&!Regex.IsMatch(notify,@"\Anotify\.mobile_app_[a-z0-9_]+\z"))throw new ArgumentException("Revisá la acción notify.mobile_app_ de esta PC.");
        var key=MusicLink.Key(cfg);
        if(!Regex.IsMatch(key,@"\Ahomedesk_[a-f0-9]{10}\z"))throw new ArgumentException("Perfil no válido.");
        var label=Regex.Replace(cfg.Name,@"[^\p{L}\p{Nd} _-]","").Trim();
        if(label=="")label=key;
        var off=notify==""?"":"\n    turn_off:\n      - action: "+notify+"\n        data:\n          message: homedesk\n          data:\n            homedesk_command: shutdown";
        return $"""
wake_on_lan:
switch:
  - platform: wake_on_lan
    name: "HomeDesk {label}"
    mac: "{card.Mac}"
    host: "{card.Host}"
    broadcast_address: "{broadcast}"
    broadcast_port: 9{off}
template:
  - button:
      - name: "Despertar {label}"
        unique_id: {key}_wake
        icon: mdi:power
        press:
          - action: wake_on_lan.send_magic_packet
            data:
              mac: "{card.Mac}"
              broadcast_address: "{broadcast}"
              broadcast_port: 9
"""+"\n";
    }
}
