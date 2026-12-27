using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace HomeDesk;
record Portable(int Format,string Favorites,string Camera,string Trigger,Rule[] Rules,Binding[] Keys,int Rate)
{
    public static Portable Export(Options o)=>new(1,o.Favorites,o.Camera,o.Trigger,o.Rules.ToArray(),o.Plus.Keys.ToArray(),o.Plus.Rate);
    public bool Safe()
    {
        var ids=Options.Entities(Favorites);
        return Format==1&&ids.Length<=6&&ids.All(Options.Valid)&&Rules.Length<=12&&Rules.All(x=>x.Valid())&&
            Keys.Length<=20&&Keys.All(k=>Options.Valid(k.Entity)&&Desk.ParseKey(k.Key,out _,out _))&&Rate is >=15 and <=3600&&
            (Camera==""||Camera.StartsWith("camera.")&&Options.Valid(Camera))&&
            (Trigger==""||Trigger.StartsWith("binary_sensor.")&&Options.Valid(Trigger));
    }
}
public partial class Desk
{
    readonly List<Reading> custom=new();
    long lastCustom=-3600000,lastLaunch=-5000;
    bool sampling;
    static string Digest(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
    static bool LocalPath(string path,string ext)=>Path.IsPathFullyQualified(path)&&!path.StartsWith("\\")&&
        Path.GetExtension(path).Equals(ext,StringComparison.OrdinalIgnoreCase)&&
        new DriveInfo(Path.GetPathRoot(path)!).DriveType==DriveType.Fixed;
    static bool AllowedFile(LocalFile f,string ext)=>LocalPath(f.Path,ext)&&File.Exists(f.Path)&&Digest(f.Path)==f.Hash;
    internal static bool GoodAlias(string alias)=>Regex.IsMatch(alias,@"\A[a-z][a-z0-9_]{0,30}\z");
    void LocalProgram(string command,string alias)
    {
        if(!DesktopActive()||!GoodAlias(alias)||Environment.TickCount64-lastLaunch<3500)return;
        var file=Extra.Apps.FirstOrDefault(x=>x.Alias==alias);
        if(file==null||!AllowedFile(file,".exe")){Status.Text="La aplicación no está autorizada o cambió.";return;}
        lastLaunch=Environment.TickCount64;
        if(command=="launch")
        {
            Process.Start(new ProcessStartInfo(file.Path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file.Path)!})?.Dispose();
            return;
        }
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file.Path)))
        {
            using(p)try
            {
                if(p.Id!=Environment.ProcessId&&p.SessionId==Process.GetCurrentProcess().SessionId&&
                    string.Equals(p.MainModule?.FileName,file.Path,StringComparison.OrdinalIgnoreCase))
                    p.CloseMainWindow();
            }catch{}
        }
    }
    async Task CustomSample()
    {
        if(sampling||!Extra.Scripts||Environment.TickCount64-lastCustom<Extra.Rate*1000L)return;
        lastCustom=Environment.TickCount64;sampling=true;
        try
        {
            var next=new List<Reading>();
            foreach(var item in Extra.Readers.Take(6).ToArray())
            {
                if(!Extra.Scripts||life.IsCancellationRequested)break;
                string output="unavailable";
                try
                {
                    if(!AllowedFile(item,".ps1"))throw new IOException();
                    var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")){
                        UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,WorkingDirectory=Path.GetDirectoryName(item.Path)!};
                    foreach(var p in new[]{"-NoLogo","-NoProfile","-NonInteractive","-File",item.Path})info.ArgumentList.Add(p);
                    using var proc=Process.Start(info)!;
                    using var limit=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
                    limit.CancelAfter(4500);
                    try
                    {
                        var buffer=new char[201];
                        var count=await proc.StandardOutput.ReadBlockAsync(buffer.AsMemory(),limit.Token);
                        if(count>200)throw new InvalidDataException();
                        await proc.WaitForExitAsync(limit.Token);
                        string line=new string(buffer,0,count).Trim();
                        if(proc.ExitCode==0&&line.Length>0&&line.All(x=>!char.IsControl(x)))output=line;
                    }
                    finally{if(!proc.HasExited)proc.Kill(true);}
                }
                catch{}
                if(Extra.Scripts&&Extra.Readers.Contains(item))next.Add(new("custom_"+item.Alias,item.Alias,output,"chart-line"));
            }
            custom.Clear();custom.AddRange(next);
        }finally{sampling=false;}
    }
}
