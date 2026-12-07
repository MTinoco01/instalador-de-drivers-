using Core;
using System.Runtime.InteropServices;
using static ScannerCases;

static class WindowsCases
{
    public static void Run()
    {
        WindowsHost Desktop(int build)=>new(new(10,0,build),Architecture.X64,Architecture.X64,true);
        var ten=Desktop(19045);
        Check(ten.Supported && ten.Label.Contains("Windows 10 22H2"),"Windows 10 22H2");
        Check(Desktop(19041).Supported && Desktop(22000).Supported && Desktop(26100).Supported,"builds aceitas");
        Check(!Desktop(18363).Supported && !Desktop(20348).Supported && !(ten with{Client=false}).Supported,"edições fora da matriz");
        Check(!(ten with{SystemArch=Architecture.Arm64}).Supported,"emulação bloqueada");
        Check((ten with{SystemArch=Architecture.Arm64,ProcessArch=Architecture.Arm64}).Supported,"ARM64 nativo");
        const string help="[/EXPORT-DRIVER arquivo] | [/add-driver pacote]";
        Check(WindowsHost.HasCommands(help,ActionKind.Install) && WindowsHost.HasCommands(help,ActionKind.Restore),"comandos de instalação");
        Check(!WindowsHost.HasCommands(help,ActionKind.RemoveAbsent),"remoção independente");
        Check(!WindowsHost.HasCommands("/add-driver /export-driver-extra",ActionKind.Install),"sem correspondência parcial");
        var host=WindowsHost.Detect();
        Console.WriteLine(host.Label+" · compatível com o executor por plataforma = "+host.Supported);
        if(host.Supported)
        {
            var actual=WindowsHost.ReadPnpHelp().GetAwaiter().GetResult();
            Check(WindowsHost.HasCommands(actual,ActionKind.Install) && WindowsHost.HasCommands(actual,ActionKind.RemoveAbsent),"PnPUtil local");
            Console.WriteLine("PnPUtil local OK (consulta de ajuda)");
        }
    }
}
