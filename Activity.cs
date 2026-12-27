using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace HomeDesk;
sealed class Activity
{
    [DllImport("user32.dll")]internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Rect bounds);
    [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
    internal static string App()
    {
        try
        {
            GetWindowThreadProcessId(GetForegroundWindow(),out uint pid);
            using var p=Process.GetProcessById((int)pid);
            return p.ProcessName;
        }catch{return "unknown";}
    }
    internal static bool Full()
    {
        var h=GetForegroundWindow();
        if(h==IntPtr.Zero||h==GetShellWindow()||!GetWindowRect(h,out var r))return false;
        var b=Forms.Screen.FromHandle(h).Bounds;
        return Math.Abs(r.Left-b.Left)<=1&&Math.Abs(r.Top-b.Top)<=1&&Math.Abs(r.Right-b.Right)<=1&&Math.Abs(r.Bottom-b.Bottom)<=1;
    }
    readonly Dictionary<string,(long rx,long tx)> prior=new();
    long tick;
    public List<Reading> Sample(Options o)
    {
        var readings=new List<Reading>();
        if(o.Foreground)
        {
            readings.Add(new("active_program","Proceso activo",App(),"application"));
            readings.Add(new("fullscreen","Pantalla completa",Full(),"fullscreen"));
        }
        if(!o.Network){prior.Clear();tick=0;return readings;}
        try
        {
            long now=Environment.TickCount64, download=0, upload=0;
            var active=new HashSet<string>();
            foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces().Where(x=>x.OperationalStatus==OperationalStatus.Up &&
                     x.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet))
            {
                var s=adapter.GetIPStatistics();
                active.Add(adapter.Id);
                if(prior.TryGetValue(adapter.Id,out var old))
                {
                    download+=Math.Max(0,s.BytesReceived-old.rx);
                    upload+=Math.Max(0,s.BytesSent-old.tx);
                }
                prior[adapter.Id]=(s.BytesReceived,s.BytesSent);
            }
            foreach(var id in prior.Keys.Except(active).ToArray())prior.Remove(id);
            readings.Add(new("network","Adaptador conectado",active.Count!=0,"lan-connect"));
            if(tick>0 && now>tick)
            {
                double Rate(long b)=>Math.Round(b*8d/(now-tick)/1000,3);
                readings.Add(new("rx","Descarga",Rate(download),"download","Mbit/s","data_rate"));
                readings.Add(new("tx","Subida",Rate(upload),"upload","Mbit/s","data_rate"));
            }
            tick=now;
        }
        catch(NetworkInformationException){prior.Clear();tick=0;}
        return readings;
    }
}

[ComImport,Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IVirtualDesktopManager
{
    [PreserveSig]int IsWindowOnCurrentVirtualDesktop(IntPtr window,out int current);
    [PreserveSig]int GetWindowDesktopId(IntPtr window,out Guid desktop);
    [PreserveSig]int MoveWindowToDesktop(IntPtr window,ref Guid desktop);
}

public partial class Desk
{
    readonly Activity activity=new();
    readonly HashSet<int> deckKeys=new();
    bool Muted()=>cfg.Extra.Gaming&&Activity.Full();
    void BindDeck(bool stop=false)
    {
        if(source==null||source.IsDisposed)return;
        foreach(int id in deckKeys)UnregisterHotKey(source.Handle,id);
        deckKeys.Clear();
        if(stop||!cfg.Extra.Deck)return;
        for(int i=1;i<=9;i++)
            if(RegisterHotKey(source.Handle,700+i,0x4006,(uint)(0x70+i-1)))deckKeys.Add(700+i);
        if(deckKeys.Count!=9)Status.Text="Algunos atajos de Stream Deck están ocupados.";
    }
    async void DeckAction(int slot)
    {
        if(!cfg.Extra.Deck||!DesktopActive())return;
        if(slot==9){BringHere();return;}
        if(!await VerifyHello())return;
        if(slot==8){OpenStudio(2);return;}
        if(slot==7){OpenCamera(false);return;}
        var ids=Options.Entities(cfg.Extra.Favorites);
        if(slot<1||slot>ids.Length||server==null||channel==null)return;
        string id=ids[slot-1];
        try
        {
            if(Options.CanToggle(id))await server.Toggle(id,channel.Token);
            else Pin(id);
        }
        catch{Status.Text="No se completó la acción del favorito.";}
    }
    void BringHere()
    {
        try
        {
            var obj=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"),true)!)!;
            var mgr=(IVirtualDesktopManager)obj;
            var anchor=Activity.GetForegroundWindow();
            if(mgr.GetWindowDesktopId(anchor,out var target)!=0||target==Guid.Empty)throw new InvalidOperationException();
            foreach(var widget in widgets.Values)
            {
                var h=new WindowInteropHelper(widget).Handle;
                if(mgr.MoveWindowToDesktop(h,ref target)!=0)throw new InvalidOperationException();
            }
            Status.Text="Widgets reunidos en el escritorio activo.";
        }
        catch{Status.Text="Activá una ventana normal en el escritorio de destino y volvé a intentar.";}
    }
}
