using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HomeDesk;
partial class HomeAssistant
{
    const int Limit=6*1024*1024;
    static BitmapSource Decode(byte[] bytes)
    {
        using var data=new MemoryStream(bytes);
        var frame=new BitmapImage();
        frame.BeginInit();frame.StreamSource=data;frame.DecodePixelWidth=700;
        frame.CacheOption=BitmapCacheOption.OnLoad;frame.EndInit();frame.Freeze();
        return frame;
    }
    internal static async Task ExtractJpeg(Stream stream,Action<byte[]> output,CancellationToken ct)
    {
        byte[] block=new byte[16384];int previous=-1;bool capture=false;
        using var current=new MemoryStream();
        while(!ct.IsCancellationRequested)
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(12000);
            int n=await stream.ReadAsync(block.AsMemory(),deadline.Token).ConfigureAwait(false);
            if(n==0)return;
            for(int i=0;i<n;i++)
            {
                byte b=block[i];
                if(!capture && previous==255 && b==216){capture=true;current.SetLength(0);current.WriteByte(255);}
                if(capture)
                {
                    if(current.Length>=Limit)throw new IOException();
                    current.WriteByte(b);
                    if(previous==255 && b==217){capture=false;output(current.ToArray());}
                }
                previous=b;
            }
        }
    }
    public async Task Watch(string id,Action<BitmapSource,string> output,CancellationToken ct)
    {
        if(!Options.Valid(id)||id!=config.Extra.Camera||!id.StartsWith("camera.")||config.PushToken=="")return;
        HttpRequestMessage Request(string path)
        {
            var req=new HttpRequestMessage(HttpMethod.Get,new Uri(new Uri(config.Address),"/api/"+path+"/"+id));
            req.Headers.Authorization=new("Bearer",config.PushToken);
            return req;
        }
        try
        {
            using var req=Request("camera_proxy_stream");
            using var live=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
            live.EnsureSuccessStatusCode();
            var type=live.Content.Headers.ContentType?.MediaType;
            if(type!="multipart/x-mixed-replace" && type!="image/jpeg")throw new IOException();
            using var stream=await live.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            long last=-150;
            await ExtractJpeg(stream,frame=>{
                if(Environment.TickCount64-last<125)return;
                last=Environment.TickCount64;
                output(Decode(frame),"En vivo · MJPEG");
            },ct).ConfigureAwait(false);
        }
        catch(Exception) when(!ct.IsCancellationRequested){}
        while(!ct.IsCancellationRequested)
        {
            using var req=Request("camera_proxy");
            using var still=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
            still.EnsureSuccessStatusCode();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(10000);
            await still.Content.LoadIntoBufferAsync(Limit,timeout.Token).ConfigureAwait(false);
            output(Decode(await still.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false)),"Capturas · cada 2 s");
            await Task.Delay(2000,ct).ConfigureAwait(false);
        }
    }
}
public partial class Desk
{
    async void OpenCamera(bool automatic)
    {
        if(video!=null||channel==null||server==null||cfg.PushToken==""||cfg.Extra.Camera=="")return;
        if(automatic && (Muted()||!cfg.Extra.AutoCamera||Environment.TickCount64-lastVideo<10000||!DesktopActive()))return;
        lastVideo=Environment.TickCount64;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(channel.Token);
        var w=Floating("HomeDesk · Cámara",420);video=w;
        var area=SystemParameters.WorkArea;
        w.Left=area.Right-438;w.Top=area.Top+20;w.ShowActivated=!automatic;
        var body=new StackPanel{Margin=new Thickness(13)};w.Content=body;
        body.Children.Add(Heading(w,cfg.Extra.Camera));
        var image=new Image{Height=225,Stretch=Stretch.Uniform};body.Children.Add(image);
        var info=Caption("Conectando…");body.Children.Add(info);
        var limit=new DispatcherTimer{Interval=TimeSpan.FromSeconds(30)};
        limit.Tick+=(_,_)=>w.Close();
        w.Closed+=(_,_)=>{limit.Stop();video=null;cancel.Cancel();};
        w.Show();if(automatic)limit.Start();
        try
        {
            var token=cancel.Token;
            var camera=cfg.Extra.Camera;
            var api=server;
            await Task.Run(()=>api.Watch(camera,(frame,state)=>{
                if(!token.IsCancellationRequested)Dispatcher.Invoke(()=>{
                    if(video==w){image.Source=frame;info.Text=state+" · "+DateTime.Now.ToString("HH:mm:ss");}
                });
            },token));
        }
        catch{if(video==w)info.Text="Cámara no disponible. Revisá permisos y entidad.";}
        if(video==w){await Task.Delay(4000);if(video==w)w.Close();}
    }
}
