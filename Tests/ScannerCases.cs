using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Core;

public static class ScannerCases
{
    public static void Check(bool condition,string name)
    {
        if (!condition) throw new Exception("Falhou: "+name);
    }
    public static void Reject<T>(Action action) where T:Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("Esperava "+typeof(T).Name);
    }
    public static void Run()
    {
        var ids=Codec.Multi(Encoding.Unicode.GetBytes("PCI\\VEN_1234&SUBSYS_12345678&REV_02\0pci\\ven_1234&subsys_12345678&rev_02\0USB\\ÁUDIO_🎧\0\0"));
        var keys=Codec.Keys(ids);
        Check(keys.Length==2 && keys[0].Raw==ids[0] && keys[1].Ordinal==2,"ordem, caixa e Unicode");
        Check(Codec.Multi([0,0,0,0]).Length==0,"lista vazia");
        var many=Enumerable.Range(0,6000).Select(i=>"ID"+i);
        Check(Codec.Multi(Encoding.Unicode.GetBytes(string.Join('\0',many)+"\0\0")).Length==6000,"lista longa");
        Reject<InvalidDataException>(()=>Codec.Multi(Encoding.Unicode.GetBytes("a\0")));
        Reject<InvalidDataException>(()=>Codec.Multi(Encoding.Unicode.GetBytes("a\0\0b\0\0")));
        Reject<DecoderFallbackException>(()=>Codec.Multi([0,216,0,0,0,0]));
        Reject<DecoderFallbackException>(()=>Codec.Text([1]));
        Reject<InvalidDataException>(()=>Codec.Text([65,0]));
        Check(Scanner.Resolve(true,true,true,false)==Presence.Present,"presente");
        Check(Scanner.Resolve(true,false,false,false)==Presence.Absent,"ausente");
        Check(Scanner.Resolve(false,true,true,false)==Presence.Unknown,"chegou durante leitura");
        Check(Scanner.Resolve(true,false,true,false)==Presence.Unknown,"remoção durante leitura");
        Check(Scanner.Resolve(true,true,true,true)==Presence.Unknown,"notificação concorrente");
        Device Make(uint problem,uint status=0x400,uint cr=0) => new()
        {
            InstanceId="TEST",Presence=Presence.Present,ConfigRet=cr,DevNodeStatus=status,
            RawProblem=problem,DriverFileTime=new DateTime(2020,1,1,0,0,0,DateTimeKind.Utc).ToFileTimeUtc()
        };
        foreach (uint n in new uint[]{10,22,28,31,39,43,45})
            Check(Make(n).ActiveProblem==n && Make(n).Diagnosis.StartsWith(n.ToString()),"CM_PROB "+n);
        Check(Make(43).Diagnosis.Contains("relatada"),"43 não presume corrupção");
        Check(Make(28,0).ActiveProblem==null,"DN_HAS_PROBLEM ausente");
        Check(Make(43,0x400,13).ActiveProblem==null,"CONFIGRET falhou");
        Check(Make(0).DriverDate==new DateOnly(2020,1,1),"data civil UTC");
        var virtualPad=new Device{InstanceId=@"swd\sample",Presence=Presence.Present,ConfigRet=0,DevNodeStatus=0x400,RawProblem=28};
        Check(DeviceAdvice.Describe(virtualPad).Contains("aplicativo que o criou"),"orientação SWD");
        Check(DeviceAdvice.Describe(virtualPad).Contains("backup"),"sem INF");
        Check(DeviceAdvice.Describe(Make(28)).Contains("IDs de hardware"),"pesquisa de hardware");
        Check(DeviceAdvice.Describe(Make(43)).Contains("eventos"),"investigar código 43");
        Check(!DeviceAdvice.Describe(Make(28,0)).Contains("bloqueada"),"ignorar problema inativo");
        Check(DeviceAdvice.Describe(Make(28,0x400,13)).Contains("Repita"),"estado indisponível");
        var restored=JsonSerializer.Deserialize<Device>(JsonSerializer.Serialize(Make(28)));
        Check(restored?.ActiveProblem==28,"JSON");
        Console.WriteLine("Scanner · testes sintéticos OK");
    }
}
