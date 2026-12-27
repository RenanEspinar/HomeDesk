using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace HomeDesk;
public partial class Desk
{
    async void OpenWake(object sender,RoutedEventArgs e)
    {
        if(await VerifyHello()&&!life.IsCancellationRequested)OpenStudio(7);
    }
    void WakePage(StackPanel page)
    {
        var refresh=Chip("Actualizar diagnóstico");
        var picker=new ComboBox{Padding=new Thickness(9),Margin=new Thickness(0,5,0,8)};
        var cardInfo=Caption("Buscando adaptadores…",14);
        var details=Caption("",13,Brushes.LightSteelBlue);
        var advanced=new Expander{Header="Estados de suspensión y última reactivación",Foreground=Mint,Content=details,Padding=new Thickness(8)};
        var off=new CheckBox{Content="Incluir solicitud de apagado con confirmación en esta PC",Foreground=Brushes.White,Margin=new Thickness(0,8,0,4)};
        var notify=new TextBox{Text=cfg.Extra.Plus.Notify,Padding=new Thickness(8),MaxLength=160};
        var offBox=new StackPanel{Visibility=Visibility.Collapsed};
        offBox.Children.Add(Caption("Acción de esta PC en Home Assistant, por ejemplo notify.mobile_app_mi_pc",13));
        offBox.Children.Add(notify);
        offBox.Children.Add(Caption("Requiere avisos conectados y permiso de energía en Centro rápido. Se cancela sin confirmación local.",13,Brushes.LightSteelBlue));
        off.Checked+=(_,_)=>offBox.Visibility=Visibility.Visible;
        off.Unchecked+=(_,_)=>offBox.Visibility=Visibility.Collapsed;
        var result=Caption("",14,Mint);
        var export=Chip("Guardar paquete YAML");
        var copy=Chip("Copiar YAML");
        var actions=new WrapPanel();
        actions.Children.Add(export);actions.Children.Add(copy);
        void Hint(string text)=>page.Children.Add(Caption(text,14,Brushes.LightSteelBlue));
        Hint("1   Elegí la tarjeta física que queda conectada al suspender. El análisis es local y no cambia la configuración.");
        page.Children.Add(picker);
        page.Children.Add(new Border{Background=Tile,Padding=new Thickness(14,6,14,6),CornerRadius=new CornerRadius(9),Child=cardInfo});
        page.Children.Add(advanced);
        refresh.HorizontalAlignment=HorizontalAlignment.Left;page.Children.Add(refresh);
        Hint("2   Comprobá Wake on LAN en BIOS/UEFI y Wake on Magic Packet en las propiedades del adaptador. Permití que reactive el equipo si Windows ofrece esa opción. En Wi-Fi se necesita WoWLAN y mantener la conexión en suspensión.");
        Hint("3   Reservá la IPv4 en el router. El paquete incluye MAC e IP locales. Crea un botón Despertar y un interruptor con estado por ping. No compartas el archivo públicamente.");
        page.Children.Add(off);page.Children.Add(offBox);page.Children.Add(actions);page.Children.Add(result);
        Hint("4   Guardá el archivo en config/packages/ del servidor. Dentro de homeassistant: usá packages: !include_dir_named packages si todavía no configuraste paquetes. Validá y reiniciá Home Assistant.");
        Hint("5   Con la PC despierta verificá el ping desde HA. Suspendela y pulsá Despertar desde el teléfono. Volvé a actualizar el diagnóstico para revisar la última reactivación. El apagado completo depende del firmware.");
        WakeReport? report=null;
        void Update()
        {
            export.IsEnabled=copy.IsEnabled=false;
            if(report==null||picker.SelectedItem is not WakeAdapter a)return;
            var target=Wake.Broadcast(a.Host,a.Prefix);
            var active=Wake.Match(report.Armed,a.Description);
            var capable=Wake.Match(report.Capable,a.Description);
            cardInfo.Text=a.Description+"\nMAC   "+(a.Mac==""?"Sin datos":a.Mac)+"     ·     Difusión   "+(target==""?"Sin red privada válida":target)+
                "\nMagic Packet   "+a.Magic+"     ·     Configurable   "+capable+"     ·     Habilitado en Windows   "+active+
                "\n"+(a.Magic.StartsWith("Desactivado")?"Activá Magic Packet en el controlador.":a.Magic=="No admitido"?"El controlador informa que no admite Magic Packet.":active=="Sí"?"Windows permite la reactivación. Falta probar el envío desde HA.":"No se confirmó la reactivación. Revisá el controlador y probá en suspensión.");
            try{Wake.Package(cfg,a,"");export.IsEnabled=copy.IsEnabled=true;result.Text="";}
            catch(ArgumentException ex){result.Text=ex.Message;}
        }
        picker.SelectionChanged+=(_,_)=>Update();
        async void Scan()
        {
            if(!refresh.IsEnabled)return;
            refresh.IsEnabled=picker.IsEnabled=export.IsEnabled=copy.IsEnabled=false;
            cardInfo.Text="Consultando Windows…";details.Text=result.Text="";
            var previous=picker.SelectedItem as WakeAdapter;
            try
            {
                report=await Wake.Inspect();
                if(!page.IsLoaded)return;
                picker.ItemsSource=report.Cards;
                if(report.Cards.Length==0){cardInfo.Text="No se detectó Ethernet ni Wi-Fi.";return;}
                picker.SelectedIndex=Math.Max(0,Array.FindIndex(report.Cards,a=>a.Mac==previous?.Mac&&a.Host==previous?.Host));
                static string Value(string v)=>v==""?"Sin datos":v;
                details.Text=Value(report.Sleep)+"\n\nÚltima reactivación\n"+Value(report.Last)+"\n\nDispositivos habilitados\n"+Value(report.Armed)+"\n\nDispositivos configurables\n"+Value(report.Capable);
                Update();
            }
            catch{cardInfo.Text="No se pudo leer el estado de red. Revisá los adaptadores y volvé a intentar.";}
            finally{refresh.IsEnabled=picker.IsEnabled=true;}
        }
        refresh.Click+=(_,_)=>Scan();
        page.Loaded+=(_,_)=>{if(report==null)Scan();};
        void Generate(bool clipboard)
        {
            try
            {
                if(picker.SelectedItem is not WakeAdapter a)return;
                string action=notify.Text.Trim();
                if(off.IsChecked==true&&action==""){result.Text="Indicá la acción de notificación de esta PC.";return;}
                string yaml=Wake.Package(cfg,a,off.IsChecked==true?action:"");
                if(clipboard){Clipboard.SetText(yaml);result.Text="YAML copiado. Incluye la dirección MAC y la IP local.";return;}
                var dialog=new SaveFileDialog{FileName=MusicLink.Key(cfg)+"_wake.yaml",Filter="Paquete de Home Assistant|*.yaml"};
                if(dialog.ShowDialog()==true){File.WriteAllText(dialog.FileName,yaml);result.Text="Paquete guardado. Instalalo en Home Assistant siguiendo el paso 4.";}
            }
            catch(ArgumentException ex){result.Text=ex.Message;}
            catch{result.Text="No se pudo exportar. Probá otra carpeta o el portapapeles.";}
        }
        copy.Click+=(_,_)=>Generate(true);
        export.Click+=(_,_)=>Generate(false);
    }
}
