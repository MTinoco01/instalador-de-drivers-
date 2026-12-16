using Core;
using System.Security.Cryptography;
using System.Windows;

namespace Ui;

public partial class MainWindow
{
    readonly Dictionary<string,string> transfers=new(StringComparer.OrdinalIgnoreCase);
    CancellationTokenSource? queueStop;
    void Stage(DriverLine line,string? text)
    {
        var id=line.Device.InstanceId;
        if(text==null)transfers.Remove(id);else transfers[id]=text;
        foreach(var row in driverLines.Where(r=>r.Device.InstanceId.Equals(id,StringComparison.OrdinalIgnoreCase)))
            row.SetStage(text);
    }

    async Task<ImportReport[]> FetchDriver(DriverLine line)
    {
        var token=queueStop?.Token??stop.Token;
        bool active=true;
        void Phase(string text){
            if(!active)return;
            Stage(line,text);
            TransferLabel.Text=text+" | "+line.Device.Name;
            ScanProgress.IsIndeterminate=true;
            ScanProgress.Value=0;
        }
        TransferLabel.Visibility=Visibility.Visible;
        Phase("Preparando download");
        var progress=new Progress<string>(Phase);
        var transfer=new Progress<TransferProgress>(p=>{
            if(!active)return;
            var percent=p.Percent;
            ScanProgress.IsIndeterminate=!percent.HasValue;
            ScanProgress.Value=percent??0;
            var caption=percent.HasValue?$"Baixando {Math.Floor(percent.Value)}%":"Baixando";
            Stage(line,caption);
            static string Size(double bytes)=>bytes>=1000000?$"{bytes/1000000:F1} MB":$"{bytes/1000:F1} KB";
            var total=p.Total.HasValue?" de "+Size(p.Total.Value):"";
            var rate=p.BytesPerSecond>0?" | "+Size(p.BytesPerSecond)+"/s":"";
            TransferLabel.Text=$"{caption} | {Size(p.Received)}{total}{rate} | {line.Device.Name}";
        });
        try{
            var reports=line.Choice.Windows is UpdateRow update?
                await Task.Run(()=>IsolatedImport.Wua(update.Offer,progress,transfer),token):
                await Task.Run(()=>IsolatedImport.CatalogUpdate(line.Choice.Catalog!.Package!.Value,token,progress,transfer),token);
            token.ThrowIfCancellationRequested();
            Stage(line,"Verificando INF");return reports;
        }finally{
            active=false;
            TransferLabel.Visibility=Visibility.Collapsed;
            ScanProgress.IsIndeterminate=true;
            ScanProgress.Value=0;
        }
    }

    async void UpdateAllClick(object sender,RoutedEventArgs e)
    {
        if(queueStop!=null){queueStop.Cancel();UpdateAll.IsEnabled=false;ScanHint.Text="Parando após a operação atual.";return;}
        if(scanning||running||busy||importing||waiting!=null||current==null)return;
        var queue=driverLines.Where(r=>DriverPlan.Eligible(r.Choice))
            .Where(r=>Provisioned||r.Choice.Windows!=null).ToArray();
        if(queue.Length==0){ScanHint.Text="Nenhum pacote elegível para esta edição.";return;}
        if(Provisioned && Requirements(ActionKind.Install) is {Length:>0} issues){ScanHint.Text=string.Join("\n",issues);return;}
        int done=0;
        bool confirmed=false;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        busy=true;Rescan.IsEnabled=Findings.IsEnabled=false;
        string outcome="Concluído";
        try{
            string action=Provisioned?
                "Atualizar os drivers abaixo? Cada instalação exige backup, ponto de restauração e autorização do Windows.":
                "Baixar e verificar os pacotes abaixo? Esta prévia não instala drivers.";
            var plan=string.Join("\n",queue.Select(l=>$"{l.Device.Name}    {l.Installed} → {l.Latest}"));
            if(!Ask($"{action}\n\n{plan}\n\nPacotes piloto e itens que exigem revisão ficarão de fora."))return;
            confirmed=true;queueStop=cancel;
            ScanProgress.Visibility=Visibility.Visible;UpdateAll.Content="Parar após o atual";
            foreach(var row in queue)Stage(row,"Na fila");
            foreach(var expected in queue){
                if(cancel.IsCancellationRequested)break;
                var line=driverLines.FirstOrDefault(l=>l.Device.InstanceId==expected.Device.InstanceId);
                if(line==null||!DriverPlan.SameOffer(expected.Choice,line.Choice)||current==null||
                    !current.Devices.Contains(line.Device)||Status.Text.StartsWith("Varredura incompleta")){
                    Stage(expected,"Repetir scan");continue;
                }
                ScanHint.Text=$"{Array.IndexOf(queue,expected)+1} de {queue.Length} | {line.Device.Name}";
                var snapshot=current;
                var choice=line.Choice;
                try{
                    if(choice.Local==null){
                        var reports=await FetchDriver(line);
                        var ranked=await RankImported(line.Device,reports);
                        if(current!=snapshot){Stage(line,"Repetir scan");break;}
                        scanLocal=scanLocal.Concat(ranked).DistinctBy(o=>(o.Device.InstanceId,o.Match.Target.Id)).ToArray();
                        ShowDrivers(snapshot.Devices.Where(d=>d.Presence==Presence.Present).ToArray(),false);
                        Findings.IsEnabled=false;
                        choice=DriverChoice.Select(line.Device,ranked.Select(o=>o.Match),[],[]);
                        if(choice.Local==null||choice.Version!=expected.Choice.Version||!DriverPlan.Eligible(choice)){
                            Stage(line,"Revisão manual");continue;
                        }
                    }
                    if(!Provisioned){Stage(line,"Verificado");done++;continue;}
                    var candidate=choice.Local!;
                    if(current!=snapshot||running||prefs.Ignored.Any(i=>i.Applies(line.Device,candidate.Target))){
                        Stage(line,"Repetir scan");continue;
                    }
                    cancel.Token.ThrowIfCancellationRequested();
                    var key=Manifests.Publish((k,_,_)=>Convert.ToHexString(SHA256.HashData(k.ExportSubjectPublicKeyInfo())));
                    ScanHint.Text=$"{line.Device.Name} | Chave SHA-256 {key}";
                    Stage(line,"Backup e instalação");
                    var reply=await Broker.Call(ActionKind.Install,line.Device,candidate.Target,default);
                    Notify(line.Device.Name+" | "+reply.Message);
                    if(!reply.Ok||!reply.Message.StartsWith("Succeeded",StringComparison.Ordinal)){
                        outcome=reply.Message;Stage(line,"Ver notificações");break;
                    }
                    done++;Stage(line,"Atualizado");
                    await Refresh(false);
                    if(current==snapshot||Status.Text.StartsWith("Varredura incompleta")){outcome="Refaça o scan";break;}
                }catch(OperationCanceledException){throw;}
                catch(Exception ex){
                    LogFailure("Lote de drivers",ex);Stage(line,"Falha");
                    outcome=ex.Message;Notify(line.Device.Name+" | "+outcome);break;
                }
            }
        }catch(OperationCanceledException){outcome="Interrompido";}
        catch(Exception ex){outcome=ex.Message;LogFailure("Lote de drivers",ex);}
        finally{
            queueStop=null;busy=false;ScanProgress.Visibility=Visibility.Collapsed;
            Findings.IsEnabled=Rescan.IsEnabled=UpdateAll.IsEnabled=true;
            UpdateAll.Content=Provisioned?"Atualizar todos":"Preparar atualizações";
            if(confirmed&&!stop.IsCancellationRequested){
                foreach(var row in queue)
                    if(transfers.GetValueOrDefault(row.Device.InstanceId) is not ("Verificado" or "Atualizado" or "Falha" or "Revisão manual" or "Ver notificações" or "Repetir scan"))
                        Stage(row,"Pendente");
                if(cancel.IsCancellationRequested)outcome="Interrompido";
                ScanHint.Text=$"{outcome} | {done} de {queue.Length} "+(Provisioned?"atualizados":"verificados");
                Notify(ScanHint.Text);
            }
        }
    }
}
