using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HomeDesk;
record Entry(DateTime Time,string Title,string Text)
{
    public string Tag{get;set;}="";
    public byte[]? Image{get;set;}
}
public partial class Desk
{
    readonly List<Entry> inbox=new();
    string InboxFile=>Path.Combine(Settings.Folder,"history-"+cfg.Id+".bin");
    int pendingImages;
    void LoadInbox()
    {
        if(!cfg.Extra.History||!File.Exists(InboxFile))return;
        try
        {
            var b=ProtectedData.Unprotect(File.ReadAllBytes(InboxFile),null,DataProtectionScope.CurrentUser);
            inbox.AddRange(JsonSerializer.Deserialize<List<Entry>>(b)!.Take(40));
        }catch{Status.Text="No se pudo leer el historial local.";}
    }
    void StoreInbox()
    {
        if(!cfg.Extra.History||life.IsCancellationRequested)return;
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            var bytes=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(inbox),null,DataProtectionScope.CurrentUser);
            File.WriteAllBytes(InboxFile+".new",bytes);
            File.Move(InboxFile+".new",InboxFile,true);
        }catch{Status.Text="No se pudo guardar el historial.";}
    }
    void ClearInbox()
    {
        inbox.Clear();
        File.Delete(InboxFile);
        File.Delete(InboxFile+".new");
    }
    async void AcceptNotice(Notice notice)
    {
        if(HandleTag(notice))return;
        if(!Muted()&&DesktopActive()&&!NativeNotice(notice))ShowNotice(notice.Title,notice.Message,notice);
        if(!cfg.Extra.History)return;
        var entry=new Entry(DateTime.Now,notice.Title,notice.Message){Tag=notice.Tag};
        inbox.Insert(0,entry);
        if(inbox.Count>40)inbox.RemoveRange(40,inbox.Count-40);
        foreach(var item in inbox.Skip(10))item.Image=null;
        StoreInbox();
        if(!cfg.Extra.Pictures||notice.ImageEntity==""||notice.ImageEntity!=cfg.Extra.Camera ||
           server==null||channel==null||pendingImages>=2)return;
        pendingImages++;
        try
        {
            var ct=channel.Token;
            var image=await server.Thumbnail(notice.ImageEntity,ct);
            if(!ct.IsCancellationRequested&&cfg.Extra.History&&cfg.Extra.Pictures&&inbox.Take(10).Contains(entry))
            {entry.Image=image;StoreInbox();}
        }
        catch{Status.Text="Aviso recibido sin captura de la cámara.";}
        finally{pendingImages--;}
    }
    readonly Dictionary<Rule,string> lastStates=new();
    readonly Dictionary<Rule,long> fired=new();
    bool checking;
    string ruleStatus="Esperando cambios";
    async Task RunRules(CancellationToken ct)
    {
        if(checking)return;
        checking=true;
        try
        {
            var rules=cfg.Extra.Rules.ToArray();
            await Task.WhenAll(rules.Select(async r=>{
                if(!r.Valid()||server==null)return;
                if(r.Source=="@app"&&!cfg.Extra.Foreground){lastStates.Remove(r);return;}
                try
                {
                    var next=r.Source switch
                    {
                        "@time"=>DateTime.Now.ToString("HH:mm",System.Globalization.CultureInfo.InvariantCulture),
                        "@lock"=>locked?"on":"off",
                        "@display"=>monitor switch{0=>"off",1=>"on",2=>"dim",_=>"unknown"},
                        "@app"=>Activity.App(),
                        "@full"=>Activity.Full()?"on":"off",
                        "@ac"=>SystemInformation.PowerStatus.PowerLineStatus switch {PowerLineStatus.Online=>"on",PowerLineStatus.Offline=>"off",_=>"unknown"},
                        _=>await server.State(r.Source,ct,true)
                    };
                    if(ct.IsCancellationRequested||!cfg.Extra.Rules.Contains(r))return;
                    var old=lastStates.GetValueOrDefault(r);lastStates[r]=next;
                    long now=Environment.TickCount64;
                    if(!r.Fires(old,next)||now-fired.GetValueOrDefault(r,-86400000)<r.Cooldown*1000L)return;
                    if(r.Condition!=""&&!string.Equals(await server.State(r.Condition,ct,true),r.Required,StringComparison.OrdinalIgnoreCase))return;
                    if(ct.IsCancellationRequested||!cfg.Extra.Rules.Contains(r))return;
                    fired[r]=now;
                    if(r.Action=="Avisar")AcceptNotice(new("Regla de HomeDesk",r.Target,""));
                    else if(r.Action=="Cámara")OpenCamera(true);
                    else await server.SetDevice(r,ct);
                    ruleStatus=DateTime.Now.ToShortTimeString()+" · "+r.Source+" → "+r.Action;
                }
                catch{lastStates.Remove(r);ruleStatus="Revisá la regla de "+r.Source;}
            }));
        }
        catch{ruleStatus="No se pudieron evaluar las reglas.";}
        finally{checking=false;}
    }
}
