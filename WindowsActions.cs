using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace HomeDesk;
public partial class Desk
{
    [DllImport("user32.dll")]static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(IntPtr desktop,int index,System.Text.StringBuilder name,int size,out int length);
    [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr desktop);
    static bool DesktopActive()
    {
        var desktop=OpenInputDesktop(0,false,0x0001);
        if(desktop==IntPtr.Zero)return false;
        try{var name=new System.Text.StringBuilder(256);return GetUserObjectInformation(desktop,2,name,512,out _)&&name.ToString().Equals("Default",StringComparison.OrdinalIgnoreCase);}finally{CloseDesktop(desktop);}
    }
    const string StartupKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static bool IsStartup()
    {
        try{using var run=Registry.CurrentUser.OpenSubKey(StartupKey);return run?.GetValue("HomeDesk") is string;}
        catch{return false;}
    }
    static void SetStartup(bool on)
    {
        using var run=Registry.CurrentUser.CreateSubKey(StartupKey);
        if(on)run.SetValue("HomeDesk","\""+Environment.ProcessPath+"\" --tray");
        else run.DeleteValue("HomeDesk",false);
    }
    long lastControl=-1000,lastRequest=-60000;
    Window? pending;
    bool HandleExtra(string cmd)
    {
        if(!cfg.Extra.Allows(cmd))return false;
        if(cmd=="camera"){OpenCamera(true);return true;}
        long now=Environment.TickCount64;
        if(now-lastControl<400)return true;
        lastControl=now;
        if(cmd is "shutdown" or "restart" or "sleep")
        {
            if(pending==null && now-lastRequest>=60000 && DesktopActive())
            {lastRequest=now;RequestPower(cmd);}
            return true;
        }
        if(cmd=="monitor_off")
        {
            if(source!=null)PostMessage(source.Handle,0x112,(IntPtr)0xF170,(IntPtr)2);
            return true;
        }
        byte key=cmd switch{"next"=>0xB0,"previous"=>0xB1,"stop"=>0xB2,"play_pause"=>0xB3,_=>0};
        if(key!=0){keybd_event(key,0,1,UIntPtr.Zero);keybd_event(key,0,3,UIntPtr.Zero);}
        return true;
    }
    void RequestPower(string cmd)
    {
        var action=cmd switch{"shutdown"=>"Apagar","restart"=>"Reiniciar",_=>"Suspender"};
        var w=Floating("Confirmar solicitud",390);pending=w;w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        w.ShowActivated=false;
        var body=new StackPanel{Margin=new Thickness(20)};w.Content=body;
        body.Children.Add(Heading(w,action+" este equipo"));
        body.Children.Add(Caption("Solicitud de Home Assistant. Guardá tu trabajo antes de confirmar. Si no respondés en 30 segundos se cancela."));
        var cancel=Chip("Cancelar");cancel.IsCancel=true;cancel.Click+=(_,_)=>w.Close();
        var accept=Chip("Confirmar "+action.ToLowerInvariant());
        var row=new WrapPanel();row.Children.Add(cancel);row.Children.Add(accept);body.Children.Add(row);
        var expiry=new DispatcherTimer{Interval=TimeSpan.FromSeconds(30)};
        expiry.Tick+=(_,_)=>w.Close();w.Closed+=(_,_)=>{expiry.Stop();pending=null;};
        accept.Click+=async (_,_)=>{
            accept.IsEnabled=false;
            if(!await VerifyHello()||pending!=w||!cfg.Extra.Power||channel==null||!DesktopActive())return;
            w.Close();
            try
            {
                if(cmd=="sleep"){if(!SetSuspendState(false,false,false))throw new InvalidOperationException();}
                else Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,"shutdown.exe"),
                    cmd=="restart"?"/r /t 0":"/s /t 0"){UseShellExecute=false,CreateNoWindow=true});
            }
            catch{Status.Text="Windows rechazó la acción de energía.";}
        };
        w.Show();expiry.Start();
    }
}
