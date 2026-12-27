using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace HomeDesk;
public partial class Desk
{
    void AddPlus(StackPanel page,TextBlock status)
    {
        var p=Extra;var o=cfg.Extra;
        var group=page;
        void Section(string name)
        {
            group=new StackPanel{Margin=new Thickness(12,6,12,12)};
            var exp=new Expander{Header=name,Foreground=Mint,Background=Tile,Content=group,IsExpanded=page.Children.Count==1,
                Margin=new Thickness(0,5,0,4),Padding=new Thickness(9)};
            page.Children.Add(exp);
        }
        void Info(string text)=>group.Children.Add(Caption(text,13,Brushes.LightSteelBlue));
        TextBox Input(string title,string text="")
        {
            Info(title);var t=new TextBox{Text=text,Padding=new Thickness(7),MaxLength=160};
            group.Children.Add(t);return t;
        }
        CheckBox Flag(string name,bool current)
        {
            var c=new CheckBox{Content=name,IsChecked=current,Foreground=Brushes.White,Margin=new Thickness(0,6,0,5)};
            group.Children.Add(c);return c;
        }
        void Do(string title,Func<Task> action)
        {
            var b=Chip(title);group.Children.Add(b);
            b.Click+=async (_,_)=>{
                b.IsEnabled=false;status.Text="";
                try{await action();if(status.Text=="")status.Text="Listo.";}
                catch{status.Text="No se completó la acción. Revisá valores, acceso y conexión.";}
                finally{b.IsEnabled=true;}
            };
        }
        void Save(string title,Action action)=>Do(title,()=>{action();return Task.CompletedTask;});
        Section("Panel, avisos y sensores de Windows");
        var auto=Flag("Acceso automático al panel con el token de avisos · solo HTTPS",p.AutoLogin);
        Info("Solo para servidores y tarjetas de confianza. El panel tendrá acceso a la cuenta del token.");
        var native=Flag("Notificaciones nativas para avisos simples · versión instalada",p.Native);
        var sensors=Flag("Enviar IP local, adaptador, sesión bloqueada y pantalla",p.MoreSensors);
        Save("Guardar panel y sensores",()=>{
            if(auto.IsChecked==true&&(!cfg.Address.StartsWith("https://")||cfg.PushToken==""))
            {status.Text="Activá los avisos en un servidor HTTPS primero.";return;}
            p.MoreSensors=sensors.IsChecked==true;p.Native=native.IsChecked==true;
            p.AutoLogin=auto.IsChecked==true;cfg.Save();nextSend=DateTime.MinValue;
            ResetDashboard();
        });

        Section("Reproductor, salidas de audio y voz");
        Info("Los permisos de volumen y multimedia se habilitan en Mi PC y Centro rápido. La salida predeterminada cambia para toda la sesión.");
        var tts=Flag("Leer mensajes en voz alta con Windows",p.Tts);
        var sourceFlag=Flag("Permitir selección de salida de audio y enviar nombres",p.Source);
        var media=Flag("Publicar título, artista, volumen y estado del reproductor",p.ShareMedia);
        var notify=Input("Acción del equipo, por ejemplo notify.mobile_app_mi_pc",p.Notify);
        Info("Transporte actual: "+route+". Sin broker se usa WebSocket. Para MQTT configurá un host TLS con certificado válido en 8883.");
        var host=Input("Broker MQTT · solo el host, sin puerto",p.Broker);
        var user=Input("Usuario MQTT",p.User);
        Info("Contraseña · vacío conserva la actual para el mismo servidor y usuario");
        var pass=new PasswordBox{Padding=new Thickness(7)};group.Children.Add(pass);
        Save("Guardar audio y transporte",()=>{
            var broker=host.Text.Trim();
            if(broker!=""&&Uri.CheckHostName(broker)==UriHostNameType.Unknown)throw new ArgumentException();
            var target=notify.Text.Trim();
            if(media.IsChecked==true&&(!target.StartsWith("notify.mobile_app_")||!Options.Valid(target)))throw new ArgumentException();
            if(broker!=p.Broker||user.Text!=p.User||broker=="")p.Password="";
            if(broker!=""&&pass.Password!="")p.Password=pass.Password;
            pass.Clear();p.Broker=broker;p.User=user.Text;p.Notify=target;
            p.Tts=tts.IsChecked==true;p.Source=sourceFlag.IsChecked==true;p.ShareMedia=media.IsChecked==true;
            cfg.Save();ResetMusic();status.Text="Guardado. Exportá el paquete y cargalo en Home Assistant.";
        });
        Save("Exportar paquete YAML de Home Assistant",()=>{
            string content=MusicLink.Package(cfg);
            var pick=new SaveFileDialog{FileName=MusicLink.Key(cfg)+".yaml",Filter="Home Assistant|*.yaml"};
            if(pick.ShowDialog()==true)File.WriteAllText(pick.FileName,content);
        });
        Section("Climatización");
        var entity=Input("Termostato","climate.sala");var targetTemp=Input("Temperatura objetivo en la unidad del servidor","21");
        Do("Enviar temperatura",async ()=>{
            if(server==null||channel==null||!double.TryParse(targetTemp.Text,out double value))throw new ArgumentException();
            await server.Climate(entity.Text.Trim(),value,channel.Token);
            status.Text="Solicitud enviada a Home Assistant.";
        });
        Section("Atajos de teclado");
        Info("Un modificador o más con letra, número o F1 a F12. Se puede alternar, activar escenas o scripts y fijar otras entidades.");
        var shortcut=Input("Combinación","Ctrl+Alt+L");var id=Input("Entidad","light.sala");
        var list=Caption("");group.Children.Add(list);
        void Keys()=>list.Text=string.Join("\n",p.Keys.Select(k=>k.Key+" → "+k.Entity));
        Keys();
        Save("Asignar o reemplazar atajo",()=>{
            var key=shortcut.Text.Replace(" ","").ToUpperInvariant();
            if(!ParseKey(key,out _,out _)||!Options.Valid(id.Text.Trim()))throw new ArgumentException();
            p.Keys.RemoveAll(k=>k.Key==key);
            if(p.Keys.Count>=20)throw new InvalidOperationException();
            p.Keys.Add(new(key,id.Text.Trim()));cfg.Save();Keys();
            status.Text=$"Atajos disponibles: {SetKeys()} de {p.Keys.Count}.";
        });
        Save("Quitar combinación escrita",()=>{p.Keys.RemoveAll(k=>k.Key==shortcut.Text.Replace(" ","").ToUpperInvariant());cfg.Save();Keys();SetKeys();});
        Section("Programas y sensores locales");
        Info("Solo autorizá archivos locales de confianza. La ruta y la huella se guardan en este perfil. Una actualización exige autorizar de nuevo. Los scripts se ejecutan con tus permisos, sin aislamiento.");
        var programs=Flag("Permitir abrir y solicitar cierre de aplicaciones autorizadas",p.Programs);
        var scripts=Flag("Ejecutar sensores PowerShell locales periódicamente",p.Scripts);
        var interval=Input("Intervalo de lectura de scripts en segundos · 15 a 3600",p.Rate.ToString());
        var alias=Input("Alias local · minúsculas, números y guion bajo","sensor_pc");
        var paths=Caption("");group.Children.Add(paths);
        void ShowFiles()=>paths.Text=string.Join("\n",p.Apps.Concat(p.Readers).Select(x=>x.Alias+" · "+x.Path));
        ShowFiles();
        void Add(bool script)
        {
            var name=alias.Text.Trim();
            if(!GoodAlias(name)||p.Readers.Concat(p.Apps).Any(x=>x.Alias==name))throw new ArgumentException();
            var dest=script?p.Readers:p.Apps;
            if(dest.Count>=(script?6:12))throw new InvalidOperationException();
            string ext=script?".ps1":".exe";
            var pick=new OpenFileDialog{Filter="Archivo local|*"+ext};
            if(pick.ShowDialog()!=true)return;
            var path=pick.FileName;
            if(!LocalPath(path,ext))throw new ArgumentException();
            if(MessageBox.Show("¿Autorizar "+path+" como "+name+"?","Permiso local",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            dest.Add(new(name,path,Digest(path)));cfg.Save();ShowFiles();
        }
        Save("Autorizar programa .exe",()=>Add(false));
        Save("Autorizar sensor .ps1",()=>Add(true));
        Save("Revocar alias escrito",()=>{p.Apps.RemoveAll(x=>x.Alias==alias.Text.Trim());p.Readers.RemoveAll(x=>x.Alias==alias.Text.Trim());custom.Clear();cfg.Save();ShowFiles();});
        Save("Aplicar permisos locales",()=>{
            if(!int.TryParse(interval.Text,out int rate)||rate is <15 or >3600)throw new ArgumentException();
            p.Rate=rate;p.Programs=programs.IsChecked==true;p.Scripts=scripts.IsChecked==true;
            cfg.Save();custom.Clear();lastCustom=-3600000;
        });
        Section("Copia de configuración");
        Info("Favoritos, cámara, timbre, reglas, atajos e intervalo. Revisá los textos antes de compartir. No se exportan credenciales, permisos ni archivos autorizados.");
        Save("Exportar JSON",()=>{
            var pick=new SaveFileDialog{FileName="HomeDesk.json",Filter="JSON|*.json"};
            if(pick.ShowDialog()==true)File.WriteAllText(pick.FileName,JsonSerializer.Serialize(Portable.Export(o),new JsonSerializerOptions{WriteIndented=true}));
        });
        Save("Restaurar desde JSON",()=>{
            var pick=new OpenFileDialog{Filter="JSON|*.json"};
            if(pick.ShowDialog()!=true)return;
            if(new FileInfo(pick.FileName).Length>64000)throw new ArgumentException();
            var data=JsonSerializer.Deserialize<Portable>(File.ReadAllBytes(pick.FileName))!;
            if(!data.Safe())throw new ArgumentException();
            if(MessageBox.Show($"Se reemplazarán favoritos, cámara, {data.Rules.Length} reglas y {data.Keys.Length} atajos. Las reglas y atajos importados se activarán. ¿Revisaste el JSON y confiás en él?","Restaurar",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            o.Favorites=data.Favorites;o.Camera=data.Camera;o.AutoCamera=false;o.Trigger=data.Trigger;o.Rules=data.Rules.ToList();
            p.Keys=data.Keys.ToList();p.Rate=data.Rate;cfg.Save();SetKeys();StopLive();
        });
    }
    void ResetDashboard()
    {
        webLogin=false;origin=null;
        var web=PanelWeb.CoreWebView2;
        if(web!=null){web.Stop();web.WebMessageReceived-=WebRequest;web.Settings.IsWebMessageEnabled=false;
            if(injected!=null){web.RemoveScriptToExecuteOnDocumentCreated(injected);injected=null;}
            web.Navigate("about:blank");
        }
        Local(this,new RoutedEventArgs());
    }
}
