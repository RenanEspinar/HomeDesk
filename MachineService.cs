using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.ServiceProcess;
namespace HomeDesk;

// Separate registration. No interaction with the desktop or incoming commands.
sealed class MachineService:ServiceBase
{
    readonly CancellationTokenSource stop=new();
    public MachineService(){ServiceName="HomeDeskMetrics";CanStop=true;AutoLog=false;}
    protected override void OnStart(string[] args){_=Task.Run(Pump);}
    protected override void OnStop()=>stop.Cancel();
    async Task Pump()
    {
        var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"HomeDeskMetrics","link.bin");
        Settings? cfg=null;
        while(!stop.IsCancellationRequested)
        {
            try
            {
                if(cfg==null)
                {
                    var data=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.LocalMachine);
                    var candidate=JsonSerializer.Deserialize<Settings>(data)!;
                    HomeAssistant.Validate(candidate.Address,false);
                    if(candidate.Hook.Length<10)throw new InvalidDataException();
                    cfg=candidate;
                }
                using var api=new HomeAssistant(cfg);
                var sample=Computer.Read().Where(x=>x.Id!="idle").ToList();
                await api.Sync(sample,()=>{},stop.Token);
            }
            catch(Exception) when(!stop.IsCancellationRequested){cfg=null;}
            await Task.Delay(60000,stop.Token);
        }
    }
}
