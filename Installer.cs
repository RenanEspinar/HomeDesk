using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace HomeDesk;
static class Installer
{
    static string? path,expected;
    static readonly string app=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","HomeDesk","HomeDesk.exe");
    public static bool Installed=>string.Equals(Environment.ProcessPath,app,StringComparison.OrdinalIgnoreCase);
    public static void Cancel(){path=expected=null;}
    public static void Schedule(string zip,string hash){if(Installed){path=zip;expected=hash;}}
    public static void ApplyOnExit()
    {
        if(!Installed||path==null||expected==null)return;
        try
        {
            var prefs=Settings.Load().Extra;
            if(!prefs.AutoInstall||prefs.UpdateKey=="")return;
            using var stream=File.OpenRead(path);
            if(!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected,StringComparison.OrdinalIgnoreCase))return;
            stream.Position=0;
            using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
            var entry=zip.GetEntry("HomeDesk-Setup.exe");
            if(entry==null||entry.Length<=0||entry.Length>230000000)return;
            string setup=Path.Combine(Settings.Folder,"Updates","HomeDesk-Setup.exe");
            entry.ExtractToFile(setup,true);
            Process.Start(new ProcessStartInfo(setup,"/VERYSILENT /NORESTART /SUPPRESSMSGBOXES /NOCLOSEAPPLICATIONS"){UseShellExecute=false});
        }
        catch{System.Windows.MessageBox.Show("La actualización no se pudo iniciar. Revisá GitHub Actions.");}
    }
}
