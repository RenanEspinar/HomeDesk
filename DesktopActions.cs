using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace HomeDesk;

public partial class Desk
{
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    CancellationTokenSource? channel;
    Window? popup;
    long lastAudio=-1000,lastLock=-60000;

    void CloseChannel()
    {
        StopLive();
        popup?.Close();
        ResetMusic();channel?.Cancel();channel?.Dispose();channel=null;
        popup?.Close();
    }
    void ShowChannel(bool running)
    {
        NewPush.Visibility=running?Visibility.Collapsed:Visibility.Visible;
        PushRunning.Visibility=running?Visibility.Visible:Visibility.Collapsed;
        PermitAudio.IsChecked=cfg.Audio;PermitLock.IsChecked=cfg.Lock;
    }
    void StartChannel(string token)
    {
        CloseChannel();
        channel=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        var ct=channel.Token;
        ShowChannel(true);
        LinkState.Text="Conectando…";
        _=Push.Listen(cfg,token,()=>{
            if(ct.IsCancellationRequested)return;
            if(cfg.PushToken!=token)
            {
                cfg.PushToken=token;
                try{cfg.Save();}
                catch{cfg.PushToken="";CloseChannel();ShowChannel(false);LinkState.Text="No se pudo proteger el token.";return;}
            }
            LinkState.Text="Conectado · avisos activos";
        },n=>{if(!ct.IsCancellationRequested)Deliver(n);},s=>{if(!ct.IsCancellationRequested)LinkState.Text=s;},ct);
    }
    async void ConnectPush(object sender,RoutedEventArgs e)
    {
        if(server==null || channel!=null)return;
        var token=PushKey.Password.Trim();PushKey.Clear();
        if(token==""){LinkState.Text="Ingresá un token vigente.";return;}
        if(cfg.Address.StartsWith("http:") && MessageBox.Show("Esta conexión local usa HTTP. Alguien en la red podría leer el token y enviar órdenes. Se recomienda HTTPS. ¿Continuar solo en esta red de confianza?","Conexión sin cifrar",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        EnableButton.IsEnabled=false;
        LinkState.Text="Habilitando Mobile App…";
        try
        {
            await server.EnablePush(life.Token);
            if(!life.IsCancellationRequested)StartChannel(token);
        }
        catch{LinkState.Text="No se pudo activar Mobile App. Revisá la conexión y reintentá.";}
        finally{EnableButton.IsEnabled=true;}
    }
    void SetPermissions(object sender,RoutedEventArgs e)
    {
        cfg.Audio=PermitAudio.IsChecked==true;cfg.Lock=PermitLock.IsChecked==true;
        try{cfg.Save();}
        catch{StopPush(sender,e);}
    }
    void StopPush(object sender,RoutedEventArgs e)
    {
        CloseChannel();cfg.PushToken="";cfg.Audio=cfg.Lock=false;
        cfg.Extra.ClearRemote();ResetDashboard();
        ShowChannel(false);LinkState.Text="Desconectado · controles desactivados";
        try{cfg.Save();}
        catch{LinkState.Text="Error de guardado. Revocá el token en Home Assistant antes de reiniciar.";}
    }
    void Deliver(Notice notice)
    {
        if(notice.Command==""){AcceptNotice(notice);return;}
        if(HandlePlus(notice)||HandleExtra(notice.Command))return;
        if(!notice.Allowed(cfg.Audio,cfg.Lock))
        {
            LinkState.Text="Orden no permitida · "+DateTime.Now.ToString("HH:mm:ss");return;
        }
        long now=Environment.TickCount64;
        if(notice.Command=="lock")
        {
            if(now-lastLock<60000)return;
            lastLock=now;
            LinkState.Text=LockWorkStation()?"Bloqueo solicitado":"Windows rechazó el bloqueo";
            return;
        }
        if(now-lastAudio<350)return;
        lastAudio=now;
        byte key=notice.Command switch{"volume_up"=>0xAF,"volume_down"=>0xAE,"mute_toggle"=>0xAD,_=>0};
        if(key==0)return;
        keybd_event(key,0,1,UIntPtr.Zero);
        keybd_event(key,0,3,UIntPtr.Zero);
        LinkState.Text="Control de audio · "+DateTime.Now.ToString("HH:mm:ss");
    }

    void PreviewNotice(object sender,RoutedEventArgs e)=>ShowNotice("Timbre","Hay alguien en la puerta. Este es un aviso de prueba local.");
    internal void ShowNotice(string title,string message,Notice? notice=null)
    {
        popup?.Close();
        var area=SystemParameters.WorkArea;
        var toast=new Window{MaxHeight=area.Height-28,Width=Math.Min(374, area.Width),SizeToContent=SizeToContent.Height,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,
            ShowInTaskbar=false,ShowActivated=false,Focusable=notice?.Buttons.Exists(a=>a.Id=="REPLY")==true,Background=Brushes.Transparent,
            AllowsTransparency=true,WindowStartupLocation=WindowStartupLocation.Manual};
        var panel=new StackPanel();
        panel.Children.Add(new TextBlock{Text="HOMEDESK     ·     HOME ASSISTANT",FontSize=12,
            Foreground=new SolidColorBrush(Color.FromRgb(103,232,203)),FontWeight=FontWeights.Bold});
        panel.Children.Add(new TextBlock{Text=title==""?"Aviso":title,FontSize=19,FontWeight=FontWeights.SemiBold,
            Foreground=Brushes.White,Margin=new Thickness(0,8,0,4),TextWrapping=TextWrapping.Wrap});
        panel.Children.Add(new TextBlock{Text=message,FontSize=15,Foreground=Brushes.WhiteSmoke,TextWrapping=TextWrapping.Wrap});
        if(notice!=null && notice.Buttons.Count>0)
        {
            var choices=new WrapPanel{Margin=new Thickness(0,10,0,0)};
            foreach(var choice in notice.Buttons)
            {
                if(choice.Id=="REPLY")continue;
                var button=Chip(choice.Caption);
                button.Click+=async (_,_)=>{
                    toast.Close();
                    try
                    {
                        if(server!=null && channel!=null && await VerifyHello())
                        {
                            await server.Answer(choice.Id,channel.Token);
                            LinkState.Text="Respuesta enviada";
                        }
                    } catch{LinkState.Text="No se pudo enviar la respuesta.";}
                };
                choices.Children.Add(button);
            }
            panel.Children.Add(choices);
        }
        if(notice!=null && notice.Buttons.Exists(a=>a.Id=="REPLY"))
        {
            var reply=new TextBox{MaxLength=300,Padding=new Thickness(7),Margin=new Thickness(0,6,0,0)};
            var send=Chip("Enviar respuesta");
            send.Click+=async (_,_)=>{
                if(string.IsNullOrWhiteSpace(reply.Text)||channel==null||server==null)return;
                try{if(await VerifyHello()&&channel!=null){await server.Reply(reply.Text,notice.Tag,channel.Token);toast.Close();}}
                catch{LinkState.Text="No se pudo enviar la respuesta.";}
            };
            panel.Children.Add(reply);panel.Children.Add(send);
        }
        toast.Content=new Border{Child=panel,CornerRadius=new CornerRadius(12),Padding=new Thickness(19),
            Background=new SolidColorBrush(Color.FromRgb(22,42,63)),BorderBrush=Brushes.SlateGray,BorderThickness=new Thickness(1)};
        toast.SizeChanged+=(_,_)=>{toast.Left=area.Right-toast.Width-14;toast.Top=area.Bottom-toast.ActualHeight-14;};
        var hide=new DispatcherTimer{Interval=TimeSpan.FromSeconds(notice?.Buttons.Count>0?30:9)};
        hide.Tick+=(_,_)=>{if(!toast.IsKeyboardFocusWithin)toast.Close();};
        toast.MouseLeftButtonDown+=(_,e)=>{if(notice?.Buttons.Count is not >0)toast.Close();};
        toast.Closed+=(_,_)=>{hide.Stop();if(popup==toast)popup=null;};
        popupTag=notice?.Tag??"";popup=toast;toast.Show();hide.Start();
    }
}
