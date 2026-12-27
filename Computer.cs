using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Geolocation;

namespace HomeDesk;

record Reading(string Id, string Name, object Value, string Icon, string? Unit=null, string? Class=null)
{
    public string Kind => Value is bool ? "binary_sensor" : "sensor";
    public string Display => Value is bool b ? (b ? "Sí" : "No") : $"{Value} {Unit}".Trim();
    public object Registration => new {
        type=Kind, unique_id=Id, name=Name, state=Value, icon="mdi:"+Icon,
        unit_of_measurement=Unit, device_class=Class,
        state_class=Unit==null ? null : "measurement"
    };
    public object Update => new {type=Kind, unique_id=Id, state=Value, icon="mdi:"+Icon};
}

static class Computer
{
    [StructLayout(LayoutKind.Sequential)]
    struct Power { public byte AC, Flags, Percent, Saver; public uint Left, Full; }
    [StructLayout(LayoutKind.Sequential)]
    struct Memory { public uint Length, Load; public ulong Total, Free, Page, FreePage, Virtual, FreeVirtual, Ext; }
    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint Size, Tick; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power status);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory status);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Input input);
    static ulong oldIdle, oldTotal;
    public static List<Reading> Read()
    {
        var r=new List<Reading>();
        if(GetSystemTimes(out var idle,out var kernel,out var user))
        {
            var total=kernel+user;
            if(oldTotal>0 && total>oldTotal && idle>=oldIdle)
                r.Add(new("cpu","CPU",Math.Round(Math.Clamp(100.0-100.0*(idle-oldIdle)/(total-oldTotal),0,100),1),"cpu-64-bit","%"));
            oldIdle=idle; oldTotal=total;
        }
        var m=new Memory{Length=(uint)Marshal.SizeOf<Memory>()};
        if(GlobalMemoryStatusEx(ref m)) r.Add(new("memory","RAM en uso",m.Load,"memory","%"));
        var disk=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        r.Add(new("free","Disco libre",Math.Round(disk.AvailableFreeSpace/1073741824d,1),"harddisk","GiB","data_size"));
        r.Add(new("uptime","Tiempo encendido",Environment.TickCount64/60000,"timer-outline","min","duration"));
        var input=new Input{Size=8};
        if(GetLastInputInfo(ref input))
            r.Add(new("idle","Inactividad",unchecked((uint)Environment.TickCount-input.Tick)/60_000,"mouse","min","duration"));
        if(GetSystemPowerStatus(out var p))
        {
            if(p.AC<=1) r.Add(new("ac","Corriente externa",p.AC==1,"power-plug",null,"plug"));
            if((p.Flags&128)==0 && p.Percent<=100)
            {
                r.Add(new("battery","Batería",(int)p.Percent,"battery","%","battery"));
                r.Add(new("charging","Cargando",(p.Flags&8)!=0,"battery-charging",null,"battery_charging"));
            }
        }
        return r;
    }
    public static async Task<object> Position()
    {
        var geo=new Geolocator{DesiredAccuracy=PositionAccuracy.Default};
        var pos=await geo.GetGeopositionAsync(TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(12));
        var point=pos.Coordinate.Point.Position;
        return new {gps=new[]{point.Latitude,point.Longitude},gps_accuracy=(int)Math.Ceiling(pos.Coordinate.Accuracy)};
    }
}
