using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Speech.Recognition;
using System.Threading.Tasks;

namespace HomeDesk;
public partial class Desk
{
    Window? studio;
    async void Studio(object sender,RoutedEventArgs e)
    {
        if(studio!=null){studio.Activate();return;}
        if(await VerifyHello()&&!life.IsCancellationRequested)OpenStudio();
    }
    internal void OpenStudio(int index=0)
    {
        if(studio!=null){if(studio.Content is DockPanel dock && dock.Children.OfType<TabControl>().FirstOrDefault() is {} existing)existing.SelectedIndex=index;studio.Activate();return;}
        var opts=cfg.Extra;
        var window=new Window{Width=960,Height=690,MinWidth=680,MinHeight=470,Title="HomeDesk · Estudio",Background=Navy,
            FontFamily=new FontFamily("Segoe UI"),FontSize=15,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        studio=window;window.Closed+=(_,_)=>studio=null;
        var frame=new DockPanel{Margin=new Thickness(22)};
        window.Content=frame;
        var title=Caption("Estudio     /     "+cfg.Name+"     ·     Perfil "+Settings.Slot,21,Mint);
        DockPanel.SetDock(title,Dock.Top);frame.Children.Add(title);
        var status=Caption(cfg.PushToken==""?"Activá avisos en Mi PC para usar Home Assistant.":"Servidor activo · "+cfg.Address,14,Mint);
        DockPanel.SetDock(status,Dock.Bottom);frame.Children.Add(status);
        var tabs=new TabControl{Background=Navy,BorderThickness=new Thickness(0),Margin=new Thickness(0,14,0,8)};
        frame.Children.Add(tabs);
        StackPanel Page(string label,string heading)
        {
            var p=new StackPanel{Margin=new Thickness(8,14,15,10)};
            p.Children.Add(Caption(heading,19,Mint));
            tabs.Items.Add(new TabItem{Header=label,Padding=new Thickness(12,8,12,8),Content=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=p}});
            return p;
        }
        void Info(Panel p,string text)=>p.Children.Add(Caption(text,14,Brushes.LightSteelBlue));
        TextBox Input(Panel p,string hint,string value="")
        {
            Info(p,hint);
            var t=new TextBox{Background=Tile,CaretBrush=Mint,Foreground=Brushes.White,Padding=new Thickness(9),BorderThickness=new Thickness(0),Text=value,MaxLength=240};
            p.Children.Add(t);return t;
        }
        ComboBox Pick(Panel p,string label,string[] items)
        {
            Info(p,label);
            var c=new ComboBox{ItemsSource=items,SelectedIndex=0,Padding=new Thickness(7)};
            p.Children.Add(c);return c;
        }
        CheckBox Check(Panel p,string title,bool on)
        {
            var box=new CheckBox{Content=title,IsChecked=on,Foreground=Brushes.White,Margin=new Thickness(0,9,0,6)};
            p.Children.Add(box);return box;
        }
        Button Do(Panel p,string caption,Func<Task> click)
        {
            var b=Chip(caption);
            b.Click+=async (_,_)=>{
                b.IsEnabled=false;
                try{await click();}
                catch{status.Text="No se completó la operación. Revisá permisos, servidor y configuración.";}
                finally{b.IsEnabled=true;}
            };
            p.Children.Add(b);return b;
        }
        bool Online()
        {
            if(server!=null && channel!=null && cfg.PushToken!="")return true;
            status.Text="Conectá los avisos de este perfil en Mi PC.";return false;
        }
        var rules=Page("Reglas","Cuando cambie un estado");
        Info(rules,"Hasta 12 reglas locales. Se evalúan cada 5 s con el canal habilitado. Una regla nueva espera el primer cambio.");
        var src=Input(rules,"Entidad o @app, @full, @ac, @time, @lock, @display","binary_sensor.movimiento");
        var match=Input(rules,"Valor, hora HH:mm, umbral >25 o <20, o proceso sin .exe","on");
        var guard=Input(rules,"Condición adicional · otra entidad (opcional)");
        var requiredState=Input(rules,"Estado requerido de esa entidad","on");
        var cooldown=Input(rules,"Espera mínima entre ejecuciones (1–86400 segundos)","30");
        var act=Pick(rules,"Acción",new[]{"Avisar","Encender","Apagar","Escena","Cámara"});
        var dest=Input(rules,"Texto del aviso o entidad de destino · para Cámara se usa la cámara guardada","Movimiento detectado");
        var items=new StackPanel();
        void Refresh()
        {
            items.Children.Clear();
            Info(items,ruleStatus);
            foreach(var r in opts.Rules)
            {
                var row=new DockPanel();
                var remove=Chip("Eliminar");DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
                row.Children.Add(Caption($"{r.Source}  →  {r.Match}    ·    {r.Action}  {r.Target}   ·   {r.Cooldown}s  {(r.Condition==""?"":"si "+r.Condition+" = "+r.Required)}"));
                remove.Click+=(_,_)=>{
                    opts.Rules.Remove(r);lastStates.Remove(r);fired.Remove(r);
                    try{cfg.Save();Refresh();}catch{status.Text="No se pudo guardar la eliminación.";}
                };
                items.Children.Add(row);
            }
        }
        Do(rules,"Agregar y activar regla",()=>{
            var r=new Rule(src.Text.Trim(),match.Text.Trim(),(string)act.SelectedItem,act.SelectedIndex==4?"":dest.Text.Trim()){Condition=guard.Text.Trim(),Required=requiredState.Text.Trim(),Cooldown=int.Parse(cooldown.Text)};
            if(!r.Valid()||opts.Rules.Contains(r)||opts.Rules.Count>=12)status.Text="Revisá los campos, duplicados y el límite de 12 reglas.";
            else if(r.Action=="Cámara"&&(!opts.AutoCamera||opts.Camera==""))status.Text="Activá la cámara automática en Centro rápido.";
            else if(r.Source=="@app"&&!opts.Foreground)status.Text="Activá Proceso activo en Windows para esta regla.";
            else{opts.Rules.Add(r);cfg.Save();Refresh();status.Text="Regla guardada.";}
            return Task.CompletedTask;
        });
        rules.Children.Add(items);Refresh();

        var lights=Page("Luces","Brillo y color");
        var lamp=Input(lights,"Entidad de iluminación",Options.Entities(opts.Favorites).FirstOrDefault(x=>x.StartsWith("light."))??"light.sala");
        var mode=Pick(lights,"Enviar únicamente ajustes compatibles con tu lámpara",new[]{"Brillo","RGB","Blanco"});
        Slider Range(string label,int min,int max,int initial)
        {
            var text=Caption(label+" · "+initial);lights.Children.Add(text);
            var slider=new Slider{Minimum=min,Maximum=max,Value=initial,TickFrequency=1,IsSnapToTickEnabled=true};
            slider.ValueChanged+=(_,_)=>text.Text=label+" · "+(int)slider.Value;
            lights.Children.Add(slider);return slider;
        }
        var level=Range("Brillo (%) · 0 apaga",0,100,70);
        var red=Range("Rojo",0,255,255);var green=Range("Verde",0,255,166);var blue=Range("Azul",0,255,60);
        var temp=Range("Blanco (K)",1500,10000,3500);
        var swatch=new Border{Height=18,CornerRadius=new CornerRadius(6),Margin=new Thickness(0,8,0,8)};
        lights.Children.Add(swatch);
        void Paint()=>swatch.Background=new SolidColorBrush(Color.FromRgb((byte)red.Value,(byte)green.Value,(byte)blue.Value));
        foreach(var slider in new[]{red,green,blue})slider.ValueChanged+=(_,_)=>Paint();Paint();
        Do(lights,"Aplicar a la luz",async ()=>{
            if(!Online())return;
            await server!.Light(lamp.Text.Trim(),(int)level.Value,(string)mode.SelectedItem,(int)red.Value,(int)green.Value,(int)blue.Value,(int)temp.Value,channel!.Token);
            status.Text="Solicitud enviada a Home Assistant.";
        });

        var assist=Page("Assist","Hablar con Home Assistant");
        Info(assist,"Pulsá Escuchar, dictá en español y revisá el texto antes de enviarlo. Se utiliza el reconocedor local instalado. Solo se envía el texto confirmado a Assist.");
        var words=Input(assist,"Consulta o instrucción");
        var answer=Caption("",17,Mint);
        Do(assist,"Escuchar una frase",async ()=>{
            if(listening)return;
            listening=true;answer.Text="Escuchando…";
            try
            {
                var text=await Task.Run(Dictate);
                words.Text=text;answer.Text=text==""?"Sin dictado. Probá otra vez o escribí la orden.":"Revisá la transcripción.";
            }
            catch{answer.Text="Revisá el micrófono y el reconocimiento de voz de Windows en español. Podés escribir la orden.";}
            finally{listening=false;}
        });
        Do(assist,"Enviar a Assist",async ()=>{
            if(!Online()||string.IsNullOrWhiteSpace(words.Text))return;
            answer.Text=await server!.Converse(words.Text.Trim(),channel!.Token);
        });
        assist.Children.Add(answer);
        var history=Page("Historial","Avisos de este perfil");
        var keep=Check(history,"Guardar los últimos 40 avisos en esta PC",opts.History);
        var photos=Check(history,"Incluir capturas solicitadas de la cámara configurada (últimos 10)",opts.Pictures);
        Info(history,"Desactivar el historial elimina las copias locales. Las imágenes se obtienen de Home Assistant al recibir el mensaje.");
        var messages=new StackPanel();
        void Fill()
        {
            messages.Children.Clear();
            foreach(var item in inbox)
            {
                var data=new StackPanel{Margin=new Thickness(13)};
                data.Children.Add(Caption(item.Time.ToString("dd/MM HH:mm")+"   "+item.Title,15,Mint));
                data.Children.Add(Caption(item.Text));
                if(item.Image is {Length:>0})
                {
                    try
                    {
                        using var ms=new MemoryStream(item.Image);
                        var pic=new BitmapImage();pic.BeginInit();pic.CacheOption=BitmapCacheOption.OnLoad;pic.StreamSource=ms;pic.EndInit();
                        data.Children.Add(new Image{Source=pic,Height=165,HorizontalAlignment=HorizontalAlignment.Left});
                    }catch{Info(data,"Imagen no disponible.");}
                }
                messages.Children.Add(new Border{Background=Tile,CornerRadius=new CornerRadius(10),Margin=new Thickness(0,4,0,4),Child=data});
            }
        }
        var hr=new WrapPanel();history.Children.Add(hr);
        Do(hr,"Guardar preferencias",()=>{
            opts.History=keep.IsChecked==true;opts.Pictures=opts.History&&photos.IsChecked==true;
            photos.IsChecked=opts.Pictures;
            cfg.Save();
            if(!opts.History)ClearInbox();
            else if(!opts.Pictures){foreach(var i in inbox)i.Image=null;StoreInbox();}
            Fill();status.Text="Historial actualizado.";return Task.CompletedTask;
        });
        Do(hr,"Actualizar",()=>{Fill();return Task.CompletedTask;});
        Do(hr,"Vaciar",()=>{
            if(MessageBox.Show("¿Eliminar los avisos guardados de este perfil?","HomeDesk",MessageBoxButton.YesNo)==MessageBoxResult.Yes){ClearInbox();Fill();}
            return Task.CompletedTask;
        });
        history.Children.Add(messages);Fill();
        var win=Page("Windows","Sistema, juegos y escritorios");
        var net=Check(win,"Compartir tasas de descarga y subida y conexión del adaptador",opts.Network);
        var app=Check(win,"Compartir nombre del proceso activo y estado de pantalla completa",opts.Foreground);
        var game=Check(win,"Modo gaming · silenciar avisos y cámara automática a pantalla completa",opts.Gaming);
        var deck=Check(win,"Activar atajos para Stream Deck",opts.Deck);
        Info(win,"En Stream Deck usá Sistema → Tecla de acceso rápido. Ctrl + Mayús + F1…F6 alternan o muestran favoritos. F7 abre cámara, F8 abre Assist y F9 reúne widgets (con los mismos modificadores).");
        Do(win,"Traer widgets a este escritorio",()=>{BringHere();return Task.CompletedTask;});
        var auto=Check(win,"Actualizar la instalación al salir con el paquete de GitHub verificado",opts.AutoInstall);
        Info(win,"Solo para la instalación por usuario y con el token de Actions de Centro rápido. Habilitalo únicamente si confiás en los cambios de main. La versión portátil conserva instalación manual.");
        Do(win,"Guardar ajustes de Windows",()=>{
            opts.Network=net.IsChecked==true;opts.Foreground=app.IsChecked==true;
            opts.Gaming=game.IsChecked==true;opts.Deck=deck.IsChecked==true;
            opts.AutoInstall=auto.IsChecked==true;
            cfg.Save();BindDeck();
            if(!opts.AutoInstall)Installer.Cancel();
            else if(opts.UpdateKey!="")_=CheckUpdates(false);
            status.Text=opts.Deck?$"Atajos registrados: {deckKeys.Count} de 9.":"Ajustes guardados.";
            return Task.CompletedTask;
        });
        var hosts=Page("Servidores","Seis perfiles independientes");
        Info(hosts,"El cambio reinicia HomeDesk. Solo el perfil activo recibe avisos y comparte sensores. En un perfil vacío, vinculá el servidor desde Mi PC.");
        for(int i=1;i<=6;i++)
        {
            int slot=i;
            string desc=File.Exists(Settings.Profile(i))?"Configurado":"Disponible";
            if(slot==Settings.Slot)desc="Activo · "+cfg.Name;
            else if(File.Exists(Settings.Profile(i)))
            {
                try{desc=Settings.LoadSlot(slot).Name;}catch{desc="No legible";}
            }
            var choice=Do(hosts,"Perfil "+i+"   ·   "+desc,()=>{
                if(busy||opening){status.Text="Esperá a que termine la sincronización.";return Task.CompletedTask;}
                Settings.Select(slot);Program.Restart=true;Close();return Task.CompletedTask;
            });
            choice.IsEnabled=slot!=Settings.Slot;
        }
        AddPlus(Page("Más","Integraciones y privacidad"),status);
        WakePage(Page("Encendido","Encendido por red   /   WoL y WoWLAN"));
        tabs.SelectedIndex=index;
        window.Show();
    }
    bool listening;
    static string Dictate()
    {
        var recognizer=SpeechRecognitionEngine.InstalledRecognizers().First(x=>x.Culture.TwoLetterISOLanguageName=="es");
        using var speech=new SpeechRecognitionEngine(recognizer);
        speech.LoadGrammar(new DictationGrammar());speech.SetInputToDefaultAudioDevice();
        return speech.Recognize(TimeSpan.FromSeconds(8))?.Text??"";
    }
}
