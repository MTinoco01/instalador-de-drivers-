using Core;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ui;

public partial class MainWindow
{
    readonly Preferences prefs=Preferences.Load();
    readonly TextBox output=new(){IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=38,MaxHeight=84,Padding=new Thickness(8),Background=new SolidColorBrush(Color.FromRgb(23,23,27)),Foreground=Brushes.Gainsboro,BorderBrush=new SolidColorBrush(Color.FromRgb(44,44,50))};
    static bool NativeAvailable => File.Exists(Path.Combine(AppContext.BaseDirectory,"NativeBridge.dll"));
    bool busy;
    Device SelectedDevice()=>Rows.SelectedItem as Device??throw new InvalidOperationException("Selecione um dispositivo em Ferramentas de drivers | Dispositivos.");
    static T Pick<T>(System.Windows.Controls.Primitives.Selector list) where T:class =>
        list.SelectedItem as T??throw new InvalidOperationException("Selecione um item.");
    bool Ask(string text)=>DriverDialog.Confirm(Application.Current.Windows.OfType<Window>().FirstOrDefault(w=>w.IsActive)??this,text);
    StackPanel Page(string name,string title,string help)
    {
        var panel=new StackPanel{Margin=new Thickness(20)};
        if(title.Length>0)panel.Children.Add(new TextBlock{Text=title,FontSize=25,FontWeight=FontWeights.SemiBold});
        if(help.Length>0)LabelLine(panel,help);
        Pages.Items.Add(new TabItem{Header=name,Padding=new Thickness(9,8,9,8),Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
        return panel;
    }
    static void LabelLine(Panel p,string text)=>p.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,6)});
    static WrapPanel Bar(Panel p){var bar=new WrapPanel();p.Children.Add(bar);return bar;}
    static T Add<T>(Panel p,T control) where T:FrameworkElement {control.Margin=new Thickness(0,5,8,6);p.Children.Add(control);return control;}
    void AdminButton(Panel p,string name,ActionKind action,Func<Task<string>> run)=>ButtonFor(p,name,run,action);
    void ButtonFor(Panel p,string name,Func<Task<string>> run,ActionKind? action=null)
    {
        var b=Add(p,new Button{Content=name,Padding=new Thickness(13,8,13,8)});
        var issues=action.HasValue?Requirements(action.Value):Array.Empty<string>();
        if(issues.Length>0 || (!NativeAvailable && name is ("Importar CAB ou ZIP" or "Baixar CAB e indexar")))
        {
            b.IsEnabled=false;
            b.ToolTip=issues.Length>0?string.Join("\n",issues):"Requer NativeBridge.dll e a compilação com C++.";
            ToolTipService.SetShowOnDisabled(b,true);
        }
        b.Click+=async (_,_)=>{
            if(busy)return;
            if(scanning && action.HasValue){output.Text="Aguarde o fim do SCAN.";return;}
            busy=true;b.IsEnabled=false;activity.Visibility=Visibility.Visible;output.Text="Em andamento · "+name;
            try{output.Text=await run();}
            catch(Exception ex){LogFailure(name,ex);output.Text=Explain(ex);}
            finally{busy=false;b.IsEnabled=true;activity.Visibility=Visibility.Collapsed;}
        };
    }
    void Local(Panel p,string name,Func<string> run)=>ButtonFor(p,name,()=>Task.FromResult(run()));
    static string ReportImport(IEnumerable<ImportReport> reports)=>string.Join("\n",reports.Select(x=>
        $"{x.Targets} alvos indexados · SHA-256 {x.Hash}\n"+string.Join("\n",x.Warnings)));
    async Task<string> Admin(ActionKind action,Device? d=null,Target? target=null,Guid operation=default)
    {
        var reply=await Broker.Call(action,d,target,operation);
        if(reply.Ok && action is ActionKind.Install or ActionKind.Restore or ActionKind.RemoveAbsent) await Refresh(false);
        return (reply.Ok?"":"Solicitação recusada · ")+reply.Message;
    }
    async Task<string> InstallDriver(Option o)
    {
        if(o.Match.Decision=="Bloqueado" || prefs.Ignored.Any(i=>i.Applies(o.Device,o.Match.Target)))
            return "Pacote bloqueado ou ignorado.";
        var missing=Requirements(ActionKind.Install);
        if(missing.Length>0)return string.Join("\n",missing);
        string fingerprint=Manifests.Publish((k,r,v)=>Convert.ToHexString(SHA256.HashData(k.ExportSubjectPublicKeyInfo())));
        if(!Ask($"Versão instalada   {o.Device.DriverVersion??"desconhecida"}\n{o.Label}\nChave local SHA-256\n{fingerprint}\nContinuar para a autorização administrativa?"))return "Cancelado.";
        output.Text="Impressão da chave local · "+fingerprint;
        return await Admin(ActionKind.Install,o.Device,o.Match.Target);
    }
    readonly ProgressBar activity=new(){Height=3,IsIndeterminate=true,Visibility=Visibility.Collapsed};
    void BuildPages()
    {
        var layout=new DockPanel();
        Content=null;Content=layout;
        InstallSurfaces(layout);
        Appearance.Frame(this);
        output.SetResourceReference(Control.BackgroundProperty,"PanelSurface");
        DockPanel.SetDock(output,Dock.Bottom);output.Margin=new Thickness(12,0,12,12);
        var credit=new TextBlock{Text="© 2026  ·  Propriedade intelectual de MTinoco01",Foreground=Brushes.Silver,
            FontSize=12,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,5,0,9)};
        DockPanel.SetDock(credit,Dock.Bottom);
        layout.Children.Add(credit);
        DockPanel.SetDock(activity,Dock.Top);layout.Children.Add(activity);
        layout.Children.Add(output);layout.Children.Add(Pages);
        output.Text=GameBoost.Pending?"Há uma sessão de Game Boost para restaurar.":"Selecione um dispositivo e consulte as alternativas em Resultados.";
        if(!NativeAvailable) { Title="Atualizador local · Modo gerenciado"; output.Text+=" As ações que exigem a DLL nativa estão desativadas."; }
        if(NativeAvailable)Title="Atualizador local · Modo nativo";
        Title="MTinoco01 | "+Title+" · "+platform.Label+(Provisioned?" · Instalada":" · Projeto");
        UpdatesPage();
        var results=Page("Resultados","Drivers disponíveis","Selecione a instância em Dispositivos. A comparação usa o catálogo local. A instalação exige nova avaliação pelo auxiliar.");
        choices=Add(results,new ListBox{Height=170,DisplayMemberPath="Label"});
        var detail=Add(results,new TextBox{Height=160,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        choices.SelectionChanged+=(_,_)=>detail.Text=choices.SelectedItem is Option o?DescribeMatch(o):"";
        var actions=Bar(results);
        ButtonFor(actions,"Comparar alternativas",async ()=>{
            var d=SelectedDevice();var q=MatchRequest.From(d,current!.Host,prefs.Order);
            var rows=await Task.Run(()=>{var v=Catalog.Read(query:q);return Matching.Rank(q,v.Targets,v.Revocations,DateTimeOffset.UtcNow);});
            var shown=rows.Where(c=>prefs.ShowIgnored || !prefs.Ignored.Any(i=>i.Applies(d,c.Target))).Select(c=>new Option(d,c)).ToArray();
            choices.ItemsSource=shown;choices.SelectedIndex=shown.Length>0?0:-1;
            return $"{d.Name} · atual {d.DriverVersion??"sem versão"} · {shown.Length} de {rows.Length} alternativas. Importe pacotes em Fontes para ampliar a busca.";
        });
        ButtonFor(actions,"Comparar todos os presentes",async ()=>{
            var scan=current??throw new InvalidOperationException("Aguarde a varredura.");
            var profile=prefs.Order;
            var rows=await Task.Run(()=>{
                var view=Catalog.Read();
                var now=DateTimeOffset.UtcNow;
                return scan.Devices.Where(d=>d.Presence==Presence.Present)
                    .SelectMany(d=>Matching.Rank(MatchRequest.From(d,scan.Host,profile),view.Targets,view.Revocations,now)
                    .Select(c=>new Option(d,c))).ToArray();
            });
            var shown=rows.Where(o=>prefs.ShowIgnored || !prefs.Ignored.Any(i=>i.Applies(o.Device,o.Match.Target))).ToArray();
            choices.ItemsSource=shown;choices.SelectedIndex=shown.Length>0?0:-1;
            int devices=shown.Select(o=>o.Device.InstanceId).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            return $"{devices} dispositivos com correspondência · {shown.Length} alternativas · {shown.Count(o=>o.Match.Decision=="Bloqueado")} bloqueadas. A comparação usa somente pacotes já indexados.";
        });
        AdminButton(actions,"Instalar selecionado · UAC",ActionKind.Install,()=>InstallDriver(Pick<Option>(choices)));
        LabelLine(results,"Ignorar por 30 dias ou revogar permanentemente o pacote local. Informe o motivo.");
        var reason=Add(results,new TextBox{Padding=new Thickness(6)});
        var ignoreBar=Bar(results);
        var scope=Add(ignoreBar,new ComboBox{ItemsSource=new[]{"Pacote","Instância","Hardware"},SelectedIndex=0,Width=145});
        var ignored=new StackPanel();
        Add(results,new Expander{Header="Gerenciar exclusões temporárias",Content=ignored});
        var rules=Add(ignored,new ListBox{Height=230,ItemsSource=prefs.Ignored.ToArray()});
        Local(ignoreBar,"Ignorar",()=>{
            var o=Pick<Option>(choices);string kind=(string)scope.SelectedItem;
            if(string.IsNullOrWhiteSpace(reason.Text))return "Informe o motivo.";
            string key=kind switch{"Pacote"=>o.Match.Target.Hash,"Instância"=>Matching.Digest(o.Device.InstanceId.ToUpperInvariant()),
                _=>Matching.Digest(o.Device.HardwareKeys.First().Canonical)};
            prefs.Ignored.Add(new(kind,key,reason.Text,DateTimeOffset.UtcNow.AddDays(30)));prefs.Save();
            rules.ItemsSource=prefs.Ignored.ToArray();return "Exclusão salva. Compare novamente para atualizar a lista.";
        });
        Local(ignoreBar,"Revogar pacote",()=>{
            var o=Pick<Option>(choices);
            if(!Ask("Bloquear permanentemente este SHA-256 no catálogo?"))return "Cancelado.";
            Catalog.Revoke("artifact",o.Match.Target.Hash,reason.Text);return "Revogação registrada.";
        });
        Local(Bar(ignored),"Desfazer exclusão",()=>{prefs.Ignored.Remove(Pick<IgnoreRule>(rules));prefs.Save();rules.ItemsSource=prefs.Ignored.ToArray();return "Exclusão removida.";});
        SourcesPage();RecoveryPage();ToolsPage();HealthPage();NotificationPage();SettingsPage();
    }
    sealed record Option(Device Device,Candidate Match)
    {
        public string Label=>$"{Device.Name} · {Match.Decision} · {Match.Target.Provider} · {Match.Target.Version} · {Match.Target.Date:dd/MM/yyyy} · {Match.Target.Arch} · {Match.Target.Bytes:N0} bytes · {Match.Summary}";
    }
    void SourcesPage()
    {
        var p=Page("Fontes","Alimentar o catálogo","A importação só indexa pacotes. Consultas externas são manuais. A busca no Microsoft Update Catalog envia o Hardware ID escolhido.");
        AddVendorPanel(p);
        var bar=Bar(p);
        ButtonFor(bar,"Importar pasta INF",async ()=>{
            var f=new OpenFolderDialog{Title="Escolha uma pasta contendo apenas o pacote"};
            return f.ShowDialog()!=true?"Cancelado.":ReportImport([await Task.Run(()=>Ingest.Folder(f.FolderName))]);
        });
        ButtonFor(bar,"Importar CAB ou ZIP",async ()=>{
            var f=new OpenFileDialog{Filter="Pacotes|*.cab;*.zip"};
            return f.ShowDialog()!=true?"Cancelado.":ReportImport([await Task.Run(()=>IsolatedImport.Archive(f.FileName,"offline"))]);
        });
        ButtonFor(bar,"Indexar driver instalado",async ()=>{
            var d=SelectedDevice();
            return ReportImport([await Task.Run(()=>Ingest.Folder(Path.GetDirectoryName(LocalCopies.Locate(d.InfPath))!,"installed"))]);
        });
        Add(bar,new Button{Content="Pesquisar no catálogo Microsoft",Padding=new Thickness(13,8,13,8)}).Click+=OpenCatalog;
        LabelLine(p,"Runtimes oficiais · escolha a arquitetura do aplicativo. Para Visual C++ e DirectX informe o SHA-256 esperado. O .NET também usa o SHA-512 publicado pela Microsoft.");
        var runtimes=Add(p,new ComboBox{ItemsSource=Runtimes.Fixed(),SelectedIndex=0});
        var hash=Add(p,new TextBox{Padding=new Thickness(5),ToolTip="SHA-256 esperado"});
        var rt=Bar(p);
        ButtonFor(rt,"Consultar .NET 8 e 10",async ()=>{runtimes.ItemsSource=Runtimes.Fixed().Concat(await Runtimes.DotNet(8,stop.Token)).Concat(await Runtimes.DotNet(10,stop.Token)).ToArray();return "Índice atualizado.";});
        ButtonFor(rt,"Baixar e verificar runtime",async ()=>{var source=Pick<RuntimeSource>(runtimes);string? pin=string.IsNullOrWhiteSpace(hash.Text)?null:hash.Text.Trim();return "Verificado · SHA-256 "+await Task.Run(()=>Runtimes.Verify(source,pin,stop.Token));});
    }
    void RecoveryPage()
    {
        var p=Page("Backups","Histórico e recuperação",platform.Label+" · "+
            (platform.Block??"Plataforma compatível. Cada operação verifica os componentes necessários."));
        var tools=Bar(p);
        var report=Add(p,new TextBlock{TextWrapping=TextWrapping.Wrap,Text="Selecione um dispositivo e confira os requisitos antes de instalar."});
        ButtonFor(tools,"Verificar requisitos de instalação",async ()=>{
            report.Text="Verificando este computador…";
            report.Text=await InstallationReport(Rows.SelectedItem as Device);
            return "Confira o relatório na aba Backups. Nenhum driver foi alterado.";
        });
        Local(tools,"Abrir Windows Update",()=>{
            Process.Start(new ProcessStartInfo("ms-settings:windowsupdate"){UseShellExecute=true});
            return "O Windows Update foi aberto para consulta.";
        });
        Local(tools,"Gerenciador de Dispositivos",()=>{
            var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"mmc.exe")){UseShellExecute=false};
            info.ArgumentList.Add(Path.Combine(Environment.SystemDirectory,"devmgmt.msc"));
            Process.Start(info);
            return "Gerenciador de Dispositivos aberto.";
        });
        LabelLine(p,"Cópias locais de consulta · selecione um dispositivo com INF OEM. O ZIP é conferido por SHA-256 e não substitui o backup protegido do instalador.");
        var local=Bar(p);
        ButtonFor(local,"Exportar cópia local",async ()=>{
            var d=SelectedDevice();
            return "Cópia conferida em "+await Task.Run(()=>LocalCopies.Export(d.InfPath??""));
        });
        ButtonFor(local,"Conferir cópia",async ()=>{
            var f=new OpenFolderDialog{Title="Selecione a pasta com driver.zip e manifest.json"};
            if(f.ShowDialog()!=true)return "Cancelado.";
            var path=f.FolderName;
            var info=await Task.Run(()=>LocalCopies.Verify(path));
            return $"{info.Published} · {info.Files.Count} arquivos conferidos · SHA-256 {info.Sha256}. A conferência compara o conteúdo com o manifesto local.";
        });
        Local(local,"Abrir pasta de cópias",()=>{
            Directory.CreateDirectory(LocalCopies.Root);
            Process.Start(new ProcessStartInfo(LocalCopies.Root){UseShellExecute=true});return LocalCopies.Root;
        });
        LabelLine(p,"Operações administrativas");
        var bar=Bar(p);
        var missing=Requirements(ActionKind.Install);
        if(missing.Length>0)LabelLine(p,string.Join("\n",missing));
        LabelLine(p,"Após um reinício solicitado ou uma interrupção durante a instalação, use Reconciliar operações. Se a verificação indicar RollbackPending, restaure o backup indicado no histórico. A reconciliação apenas verifica o resultado.");
        LabelLine(p,"Testar o auxiliar solicita UAC e consulta os recursos do Windows sem instalar drivers ou criar pontos de restauração.");
        AdminButton(bar,"Testar auxiliar · UAC",ActionKind.Probe,async ()=>{
            var reply=await Broker.Call(ActionKind.Probe);
            report.Text=reply.Message;
            return reply.Message;
        });
        AdminButton(bar,"Consultar histórico",ActionKind.History,()=>Admin(ActionKind.History));
        AdminButton(bar,"Reconciliar operações",ActionKind.Reconcile,()=>Admin(ActionKind.Reconcile));
        var id=Add(p,new TextBox{Padding=new Thickness(6),ToolTip="Identificador do backup"});
        AdminButton(Bar(p),"Restaurar backup · UAC",ActionKind.Restore,()=>Admin(ActionKind.Restore,operation:Guid.Parse(id.Text.Trim())));
        LabelLine(p,"Para remover uma instância ausente, selecione-a na aba Dispositivos. O pacote permanece no Driver Store.");
        AdminButton(Bar(p),"Remover instância ausente · UAC",ActionKind.RemoveAbsent,()=>{
            var d=SelectedDevice();if(d.Presence!=Presence.Absent)throw new InvalidOperationException("A instância precisa estar ausente.");
            return Admin(ActionKind.RemoveAbsent,d);
        });
    }
    void ToolsPage()
    {
        var p=Page("Dispositivos do PC","Som, rede e tela","Ajuste o computador ou verifique os arquivos de um jogo.");
        var bar=Bar(p);
        AddDeviceControls(p,bar);
        ButtonFor(bar,"Verificar DLLs de um jogo",async ()=>{
            var f=new OpenFileDialog{Filter="Aplicativos Windows|*.exe;*.dll"};
            return f.ShowDialog()==true?await Task.Run(()=>Diagnostics.Inspect(f.FileName)):"Cancelado.";
        });
        string[] symbols=["\uE767","\uE968","\uE7F4","\uE7FC"];
        int index=0;
        foreach(var button in bar.Children.OfType<Button>())
        {
            var caption=button.Content.ToString()!;
            System.Windows.Automation.AutomationProperties.SetName(button,caption);
            var tile=new StackPanel();
            tile.Children.Add(new TextBlock{Text=symbols[index++],FontFamily=new FontFamily("Segoe MDL2 Assets"),
                FontSize=31,Foreground=Appearance.Accent,HorizontalAlignment=HorizontalAlignment.Center});
            tile.Children.Add(new TextBlock{Text=caption,Margin=new Thickness(0,14,0,0),TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap});
            button.Content=tile;button.Width=187;button.Height=122;
        }
        BuildBoost();
    }
    void SettingsPage()
    {
        var panel=Page("Configurações","Configurações","");
        Personalize(panel);
        var p=new StackPanel();
        Add(panel,new Expander{Header="Verificação de drivers e ferramentas",Content=p});
        var tools=new WrapPanel();
        Add(p,new Expander{Header="Ferramentas de drivers",Content=tools});
        Add(tools,new Button{Content="Dispositivos"}).Click+=GoDevices;
        Add(tools,new Button{Content="Windows Update"}).Click+=GoUpdates;
        Add(tools,new Button{Content="Resultados"}).Click+=(_,_)=>Navigate("Resultados");
        Add(tools,new Button{Content="Fontes"}).Click+=GoSources;
        Add(tools,new Button{Content="Catálogo Microsoft"}).Click+=OpenBatch;
        var order=Add(p,new ComboBox{ItemsSource=new[]{"Priorizar estabilidade","Priorizar versão mais recente"},SelectedIndex=(int)prefs.Order});
        var auto=Add(p,new CheckBox{Content="Repetir varredura em mudanças de hardware e a cada cinco minutos",IsChecked=prefs.AutoScan});
        var show=Add(p,new CheckBox{Content="Exibir alternativas ignoradas",IsChecked=prefs.ShowIgnored});
        var bar=Bar(p);
        Local(bar,"Salvar",()=>{prefs.Order=(Preference)order.SelectedIndex;prefs.AutoScan=auto.IsChecked==true;prefs.ShowIgnored=show.IsChecked==true;prefs.Save();return "Preferências salvas.";});
        Local(bar,"Recomendado",()=>{order.SelectedIndex=0;auto.IsChecked=true;show.IsChecked=false;return "Clique em Salvar para aplicar.";});
        Local(bar,"Cancelar alterações",()=>{order.SelectedIndex=(int)prefs.Order;auto.IsChecked=prefs.AutoScan;show.IsChecked=prefs.ShowIgnored;return "Alterações descartadas.";});
        LabelLine(p,"A API é opcional. A interface consulta o SQLite diretamente. Execute CatalogService.exe para servir manifestos em http://127.0.0.1:47831.");
    }
}





