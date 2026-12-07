using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Core;

// The UI and the elevated worker detect the host independently.
public sealed record WindowsHost(Version OS,Architecture SystemArch,Architecture ProcessArch,bool Client)
{
    public static WindowsHost Detect()
    {
        bool client=false;
        if(OperatingSystem.IsWindows())
        {
            try
            {
                client=string.Equals(Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\ProductOptions",
                    "ProductType",null) as string,"WinNT",StringComparison.OrdinalIgnoreCase);
            }
            catch(Exception ex) when(ex is UnauthorizedAccessException or IOException or System.Security.SecurityException){}
        }
        return new(Environment.OSVersion.Version,RuntimeInformation.OSArchitecture,RuntimeInformation.ProcessArchitecture,client);
    }

    public bool Supported=>Client && OS.Major==10 && OS.Minor==0 &&
        (OS.Build is >=19041 and <=19045 or >=22000) &&
        SystemArch is Architecture.X64 or Architecture.Arm64 && ProcessArch==SystemArch;

    public string Label
    {
        get
        {
            string name=!Client || OS.Major!=10?"Windows (edição cliente não confirmada)":
                OS.Build>=22000?"Windows 11":OS.Build==19045?"Windows 10 22H2":"Windows 10";
            return $"{name} · build {OS.Build} · {SystemArch.ToString().ToLowerInvariant()}";
        }
    }

    public string? Block=>Supported?null:"O executor requer Windows cliente 10 (builds 19041 a 19045) ou 11, em processo nativo x64 ou ARM64.";

    public static string PnpPath=>Path.Combine(Environment.SystemDirectory,"pnputil.exe");

    public static bool HasCommands(string help,ActionKind action)
    {
        var words=help.Split(new[]{' ','\t','\r','\n','[',']','|',','},StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return words.Contains("/export-driver") && (action switch {
            ActionKind.Install or ActionKind.Restore=>words.Contains("/add-driver"),
            ActionKind.RemoveAbsent=>words.Contains("/remove-device"),
            _=>false
        });
    }

    public static async Task<string> ReadPnpHelp()
    {
        var info=new ProcessStartInfo(PnpPath,"/?"){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Environment.SystemDirectory};
        using var p=Process.Start(info)??throw new IOException("PnPUtil indisponível.");
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var stdout=p.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr=p.StandardError.ReadToEndAsync(timeout.Token);
        await p.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        return await stdout.ConfigureAwait(false)+"\n"+await stderr.ConfigureAwait(false);
    }
}
