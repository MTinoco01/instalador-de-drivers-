using Core;
using System.IO;

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Threading;

namespace Ui;

public partial class MainWindow : Window
{
    readonly CancellationTokenSource stop=new();
    readonly DispatcherTimer timer=new() { Interval=TimeSpan.FromMilliseconds(500) };
    readonly JsonSerializerOptions pretty=new() { WriteIndented=true, Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters={new JsonStringEnumConverter()} };
    DeviceWatch? watch, selectedWatch;
    Snapshot? current;
    Dictionary<string,Device> previous=new(StringComparer.OrdinalIgnoreCase);
    Observation[] observations=[];
    DateTime next=DateTime.MaxValue, earliest;
    ulong seen;
    bool running, pending;
    string warning="";
    ulong selectedSeen;
    public MainWindow() { InitializeComponent(); BuildPages(); SetupNavigation(); HomeMetrics(); }

    void Start(object sender,RoutedEventArgs e)
    {
        try { watch=DeviceWatch.Open(); }
        catch (Exception ex) { warning="Monitoramento periódico. "+ex.Message; }
        void Pace()=>timer.Interval=TimeSpan.FromMilliseconds(
            (!IsVisible||WindowState==WindowState.Minimized)&&!ownsBoost&&gameBar==null&&hud==null?1600:500);
        StateChanged+=(_,_)=>Pace();IsVisibleChanged+=(_,_)=>Pace();Pace();
        timer.Tick+=Tick;
        timer.Start();
        Pages.SelectedItem=Home;
    }
    void Stop(object? sender,EventArgs e)
    {
        timer.Stop(); gameBar?.Close();ResumeApps(); try { if(ownsBoost)GameBoost.End(); } catch { DriverDialog.RestoreWarning(this); }
        stop.Cancel();
        finishRecord?.Invoke();
        ShowHud(false);
        tray?.Icon?.Dispose();tray?.Dispose();
        selectedWatch?.Dispose();
        // A leitura de revisão também usa SafeHandle. O scan encerra ao observar cancelamento.
        if (!running) watch?.Dispose();
    }
    
    async void Tick(object? sender,EventArgs e)
    {
        ulong revision=watch?.Revision() ?? 0;
        ulong targeted=selectedWatch?.Revision() ?? 0;
        if (revision!=seen || targeted!=selectedSeen) { seen=revision; selectedSeen=targeted; pending=true; earliest=DateTime.UtcNow.AddSeconds(1); }
        if (IsVisible && WindowState!=WindowState.Minimized && !ownsBoost && current!=null && !scanning && !busy && prefs.AutoScan && !running && (DateTime.UtcNow>=next || (pending && DateTime.UtcNow>=earliest))) await Refresh(false);
    }
    async void RefreshClick(object sender,RoutedEventArgs e) => await Refresh(false);
    async Task Refresh(bool first)
    {
        if (running || stop.IsCancellationRequested) return;
        running=true;
        pending=false;
        RefreshButton.IsEnabled=WmiButton.IsEnabled=false;
        Busy.Visibility=Visibility.Visible;
        Busy.IsIndeterminate=true;
        Status.Text="Lendo dispositivos e vínculos de driver…";
        try
        {
            if (first)
            {
                current=await Task.Run(() => {
                    using var catalog=Storage.Open(Database.Catalog,Storage.UserRoot);
                    using var cache=Storage.Open(Database.Inventory,Storage.UserRoot);
                    return Storage.Latest(cache);
                });
                if (current!=null) { Display(); Status.Text="Exibindo histórico enquanto a nova leitura é feita."; }
            }
            var scan=await Task.Run(() => {
                Func<ulong>? counter=watch is null ? null : watch.Revision;
                var result=Scanner.Scan(stop.Token,counter);
                if (result.Devices.Any(d=>d.Presence==Presence.Unknown))
                    result=Scanner.Scan(stop.Token,counter);
                stop.Token.ThrowIfCancellationRequested();
                using var db=Storage.Open(Database.Inventory,Storage.UserRoot);
                Storage.Save(db,result);
                try { ScanLog.Write(result); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { warning="Não foi possível gravar o log local."; }
                return result;
            });
            if (stop.IsCancellationRequested) return;
            previous=(current?.Devices ?? []).ToDictionary(d=>d.InstanceId,StringComparer.OrdinalIgnoreCase);
            current=scan;
            RenderOffers();
            observations=[];
            Display();
            if(!scanning && Dashboard.Visibility==Visibility.Visible)
            {
                var devices=scan.Devices.Where(d=>d.Presence==Presence.Present).ToArray();
                scanLocal=await ReadLocal(scan,devices);
                ShowDrivers(devices,false);
            }
            Status.Text=$"Leitura local concluída em {(scan.FinishedUtc-scan.StartedUtc).TotalSeconds:F2} s. " +
                $"{scan.ErrorCount} ocorrências de leitura. {warning}";
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) {}
        catch (Exception ex) { Status.Text="Varredura incompleta. Os dados anteriores podem estar desatualizados. "+ex.Message; }
        finally
        {
            running=false;
            next=DateTime.UtcNow.AddMinutes(5);
            if (stop.IsCancellationRequested) watch?.Dispose();
            Busy.IsIndeterminate=false;
            Busy.Visibility=Visibility.Hidden;
            RefreshButton.IsEnabled=true;
            WmiButton.IsEnabled=current!=null;
        }
    }
    async void WmiClick(object sender,RoutedEventArgs e)
    {
        WmiButton.IsEnabled=false;
        var generation=current?.Generation;
        Status.Text="Consultando informações complementares do WMI…";
        try
        {
            var result=await Wmi.CollectAsync(stop.Token);
            if (current?.Generation!=generation) return;
            observations=result;
            ShowDetails();
            Status.Text=$"WMI local · {result.Length} observações, {result.Count(o=>o.Error!=null)} erros. O vínculo exibido vem da SetupAPI.";
        }
        catch (Exception ex) { Status.Text="WMI indisponível. "+ex.Message; }
        finally { WmiButton.IsEnabled=!running; }
    }
    void Display()
    {
        var s=current!;
        int present=s.Devices.Count(d=>d.Presence==Presence.Present);
        int absent=s.Devices.Count(d=>d.Presence==Presence.Absent);
        Summary.Text=$"{present} presentes    ·    {absent} ausentes    ·    {s.Devices.Length-present-absent} indeterminados    ·    " +
            $"{s.Devices.Count(d=>d.ActiveProblem!=null)} com problema    |    Windows {s.Host.Version} {s.Host.Architecture}    |    {s.FinishedUtc.LocalDateTime:g}";
        ApplyFilter();
    }
    static object BindingOf(Device d) => new { d.Presence,d.ActiveProblem,d.InfPath,d.InfSection,d.Provider,d.DriverDate,d.DriverVersion };
    bool Different(Device d) => previous.Count>0 && (!previous.TryGetValue(d.InstanceId,out var old) || !BindingOf(d).Equals(BindingOf(old)));
    void Changed(object sender,RoutedEventArgs e) => ApplyFilter();
    void ApplyFilter()
    {
        if (current==null) return;
        string q=Search.Text.Trim();
        string? selected=(Rows.SelectedItem as Device)?.InstanceId;
        bool Contains(string? s) => s?.Contains(q,StringComparison.OrdinalIgnoreCase)==true;
        var list=current.Devices.Where(d=>Filter.SelectedIndex switch
        {
            1=>d.Presence==Presence.Present, 2=>d.Presence==Presence.Absent, 3=>d.ActiveProblem!=null,
            4=>d.Presence==Presence.Unknown, 5=>Different(d), _=>true
        }).Where(d=>Contains(d.Name)||Contains(d.InstanceId)||Contains(d.ClassName)||Contains(d.InfPath)||Contains(d.Diagnosis)||
            d.HardwareIds.Any(Contains)||d.CompatibleIds.Any(Contains))
            .OrderByDescending(d=>d.ActiveProblem!=null).ThenBy(d=>d.Name).ToArray();
        Rows.ItemsSource=list;
        Rows.SelectedItem=list.FirstOrDefault(d=>StringComparer.OrdinalIgnoreCase.Equals(d.InstanceId,selected)) ?? list.FirstOrDefault();
        ShowDetails();
    }
    void Selected(object sender,RoutedEventArgs e)
    {
        selectedWatch?.Dispose();
        selectedWatch=null;
        selectedSeen=0;
        if (!stop.IsCancellationRequested && watch!=null && Rows.SelectedItem is Device { Presence:Presence.Present } d)
        {
            try { selectedWatch=DeviceWatch.Open(d.InstanceId); }
            catch (InvalidOperationException ex) { warning=ex.Message; }
        }
        ShowDetails();
    }
    void ShowDetails()
    {
        if (Rows.SelectedItem is not Device d) { Details.Clear(); Advice.Text=""; return; }
        Advice.Text=DeviceAdvice.Describe(d);
        previous.TryGetValue(d.InstanceId,out var old);
        var info=new {
            current!.Generation, current.Host, current.Issues,
            Anterior=old is null ? null : BindingOf(old),
            Atual=d,
            Wmi=observations.Where(o=>o.InstanceId==null || StringComparer.OrdinalIgnoreCase.Equals(o.InstanceId,d.InstanceId))
        };
        Details.Text=JsonSerializer.Serialize(info,pretty);
    }
}
