using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Text.Json;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HomeDesk;
public partial class Desk
{
    bool updating;
    readonly DispatcherTimer updates=new(){Interval=TimeSpan.FromHours(12)};
    TextBlock? updateStatus;
    string updateMessage="Desactivadas";
    const string Repo="https://api.github.com/repos/RenanEspinar/HomeDesk/";
    const string Runs="https://github.com/RenanEspinar/HomeDesk/actions/workflows/windows.yml";
    void AddUpdateControls(StackPanel p)
    {
        p.Children.Add(Caption("Opcional · token de GitHub de acceso limitado a HomeDesk con Actions de solo lectura. Se guarda protegido por Windows. Revisa cada 12 h. Instalación manual o al salir según Estudio → Windows.",13));
        var secret=new PasswordBox{Padding=new Thickness(8),MaxLength=300};p.Children.Add(secret);
        updateStatus=Caption(updateMessage,13,Mint);p.Children.Add(updateStatus);
        var check=Chip("Buscar y descargar");var off=Chip("Quitar token");var open=Chip("Abrir GitHub");
        open.Click+=(_,_)=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Runs){UseShellExecute=true});}catch{SetUpdate("Abrí GitHub desde tu navegador.");}};
        check.Click+=async (_,_)=>{
            if(updating)return;
            if(secret.Password.Length>0)
            {
                cfg.Extra.UpdateKey=secret.Password.Trim();secret.Clear();
                try{cfg.Save();}catch{cfg.Extra.UpdateKey="";SetUpdate("No se pudo guardar.");return;}
            }
            await CheckUpdates(true);
        };
        off.Click+=(_,_)=>{
            secret.Clear();cfg.Extra.UpdateKey="";Installer.Cancel();
            try{cfg.Save();SetUpdate("Desactivadas");}
            catch{SetUpdate("Revocá el token en GitHub. No se pudo guardar.");}
        };
        var row=new WrapPanel();row.Children.Add(check);row.Children.Add(off);row.Children.Add(open);p.Children.Add(row);
    }
    void SetUpdate(string text){updateMessage=text;if(updateStatus!=null)updateStatus.Text=text;}
    async Task CheckUpdates(bool manual)
    {
        if(updating)return;
        var key=cfg.Extra.UpdateKey;
        if(key==""){if(manual)SetUpdate("Ingresá el token de GitHub o abrí Actions.");return;}
        updating=true;SetUpdate("Consultando GitHub Actions…");
        var ct=life.Token;
        string? temporary=null;
        try
        {
            using var api=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
            api.DefaultRequestHeaders.UserAgent.ParseAdd("HomeDesk/0.7.0");
            api.DefaultRequestHeaders.Authorization=new("Bearer",key);
            async Task<JsonElement> Read(string path)
            {
                using var result=await api.GetAsync(Repo+path,ct);
                result.EnsureSuccessStatusCode();
                return JsonSerializer.Deserialize<JsonElement>(await result.Content.ReadAsByteArrayAsync(ct));
            }
            var runs=await Read("actions/workflows/windows.yml/runs?branch=main&status=success&per_page=1");
            var run=runs.GetProperty("workflow_runs")[0];
            var artifacts=await Read("actions/runs/"+run.GetProperty("id").GetInt64()+"/artifacts");
            var item=artifacts.GetProperty("artifacts").EnumerateArray().FirstOrDefault(x=>!x.GetProperty("expired").GetBoolean()&&x.GetProperty("name").GetString()!.StartsWith("HomeDesk-"));
            if(item.ValueKind!=JsonValueKind.Object){SetUpdate("No hay paquetes vigentes.");return;}
            var name=item.GetProperty("name").GetString()!;
            if(!Version.TryParse(name.Split('-')[1],out var version)||version<=new Version(0,7,0))
            {SetUpdate("Sin versiones posteriores · "+DateTime.Now.ToShortTimeString());return;}
            string digest=item.GetProperty("digest").GetString()??"";
            if(!digest.StartsWith("sha256:")||digest.Length!=71)throw new InvalidDataException();
            string dir=Path.Combine(Settings.Folder,"Updates");
            Directory.CreateDirectory(dir);
            var dest=Path.Combine(dir,"HomeDesk-"+version+".zip");
            if(cfg.Extra.UpdateKey!=key)return;
            bool verified=File.Exists(dest)&&Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(dest,ct))).Equals(digest[7..],StringComparison.OrdinalIgnoreCase);
            if(!verified)
            {
                using var redirect=await api.GetAsync(Repo+"actions/artifacts/"+item.GetProperty("id").GetInt64()+"/zip",ct);
                if(redirect.StatusCode!=HttpStatusCode.Found || redirect.Headers.Location is not {IsAbsoluteUri:true,Scheme:"https"} url)throw new InvalidDataException();
                using var download=new HttpClient{MaxResponseContentBufferSize=250_000_000,Timeout=TimeSpan.FromMinutes(3)};
                var bytes=await download.GetByteArrayAsync(url,ct);
                if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(digest[7..],StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                if(cfg.Extra.UpdateKey!=key)return;
                temporary=dest+".partial";await File.WriteAllBytesAsync(temporary,bytes,ct);
                File.Move(temporary,dest,true);
            }
            SetUpdate("ZIP verificado · "+dest);
            if(key!=cfg.Extra.UpdateKey||ct.IsCancellationRequested)return;
            if(cfg.Extra.AutoInstall && Installer.Installed)
            {
                Installer.Schedule(dest,digest[7..]);
                SetUpdate("Versión "+version+" programada para instalarse al salir.");
            }
            if(!verified&&!Muted())ShowNotice("HomeDesk "+version,updateMessage);
        }
        catch{if(!ct.IsCancellationRequested && cfg.Extra.UpdateKey==key)SetUpdate("No se pudo verificar. Revisá el token y el acceso a Actions.");}
        finally{updating=false;if(temporary!=null)try{File.Delete(temporary);}catch(IOException){}}
    }
}
