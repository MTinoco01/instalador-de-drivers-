using Core;
using static ScannerCases;

static class UpdateCases
{
    public static void Run()
    {
        Device D(string id,Presence state=Presence.Present)=>new(){
            InstanceId=id,Presence=state,HardwareIds=["PCI\\ABC"],CompatibleIds=["PCI\\GEN","PCI\\ABC"],
            Provider="Vendor",DriverVersion="1.9.0.0",DriverFileTime=new DateTime(2025,1,1,0,0,0,DateTimeKind.Utc).ToFileTimeUtc()};
        Device[] devices=[D("1"),D("2"),D("3",Presence.Absent),D("4",Presence.Unknown)];
        var o=new Offer("test",1,"Vendor - 1.10.0.0","pci\\abc","vendor",false);
        UpdateRow First(Offer x)=>UpdateRow.Map(devices,[x])[0];
        Check(First(o).IndicatesNewerVersion,"versão maior com ID exato");
        Check(!First(o with{Title="Vendor - 1.9.0.0"}).IndicatesNewerVersion,"mesma versão");
        Check(!First(o with{Provider="outro"}).IndicatesNewerVersion,"fornecedor divergente");
        Check(!First(o with{Hardware=@"PCI\GEN"}).IndicatesNewerVersion,"ID apenas compatível");
        Check(!First(o with{Hardware="sem dispositivo"}).IndicatesNewerVersion,"oferta sem vínculo");
        Check(!First(o with{DriverDate=new DateOnly(2020,1,1)}).IndicatesNewerVersion,"data anterior");
        var rows=UpdateRow.Map(devices,[o,o]);
        Check(rows.Length==2 && rows.All(r=>r.Match=="Hardware" && r.Assessment=="Versão maior no título"),"IDs completos, presença e versão numérica");
        Check(UpdateRow.Map(devices,[o,o with{Revision=2}]).Length==4,"revisões distintas");
        Check(First(o with{Hardware="PCI\\GEN"}).Match=="Compatível","ID compatível");
        Check(First(o with{Hardware="PCI\\AB"}).Device==null,"prefixo insuficiente");
        Check(First(o with{Hardware=null,Provider=null}).Device==null,"oferta sem ID");
        Check(First(o with{DriverDate=new(2024,12,31)}).Assessment=="Data anterior","data anterior");
        Check(First(o with{Title="X 1.8.0.0"}).Assessment=="Versão anterior","versão anterior");
        Check(First(o with{Title="X 1.9.0.0"}).Assessment=="Mesma versão","mesma versão");
        foreach(var title in new[]{"X","X 1.2.3","X 1.2.3.4 beta","X 1.2.3.70000"})
            Check(First(o with{Title=title}).Offered=="Não informada","título ambíguo");
        Check(UpdateRow.Map(devices,[]).Length==0,"consulta sem ofertas");
    }
}
