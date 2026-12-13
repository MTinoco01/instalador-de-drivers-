using Core;
using static ScannerCases;

static class VendorCases
{
    public static async Task Run()
    {
        var host=new Host("x64","10.0.19045",null);
        Device D(string id,string name)=>new(){InstanceId=id,Presence=Presence.Present,HardwareIds=[id],FriendlyName=name,ClassName="Display"};
        var gpu=D(@"PCI\VEN_10DE&DEV_1234","NVIDIA GeForce GTX 1650");
        var absent=D(@"PCI\VEN_8086&DEV_0123","Intel");absent.Presence=Presence.Absent;
        var plan=VendorCatalog.Plan([gpu,gpu,absent,D(@"PCI\VEN_1002&DEV_1111","Vega"),D(@"USB\VID_0BDA&PID_2222","Realtek")],
            host,"Acer","Nitro AN515-43","AMD Ryzen 7 3750H");
        Check(plan.Length==4 && plan.Count(x=>x.Kind=="manual")==1,"fontes por hardware");
        const string row="""<tr><td>VGA</td><td>VGA Driver</td><td>AMD</td><td>2020/11/02</td><td>27.20.1028.1</td><td>1 MB</td><td><a href="https://global-download.acer.com/driver.zip?a=1&amp;b=2">Download</a></td></tr>""";
        Check(!VendorCatalog.AcerZip("https://global-download.acer.com.invalid/a.zip") &&
            !VendorCatalog.AcerZip("https://global-download.acer.com/a.exe"),"rejeitar origens desconhecidas");
        int calls=0;
        Task<string> Get(string url,CancellationToken token)
        {
            calls++;
            return Task.FromResult(new Uri(url).Host switch{
                "www.acer.com"=>row+row,
                "www.amd.com"=>"Windows 11 Adrenalin 22.2.2 date 2022-02-02 Windows 10 Adrenalin 23.3.3 date 2023-03-03",
                "www.nvidia.com"=>"<root><LookupValue><Name>GeForce GTX 1650</Name><Value>1</Value></LookupValue></root>",
                "gfwsl.geforce.com"=>"""{"IDS":[{"downloadInfo":{"ID":"9","Name":"Driver","Version":"600.01","IsBeta":"0","ReleaseDateTime":"2026-05-01"}}]}""",
                _=>throw new Exception("URL inesperada")});
        }
        var root=Directory.CreateTempSubdirectory("vendor-");
        try{
            var online=await VendorCatalog.Search(plan,host,true,root.FullName,Get,default);
            Check(online.All(x=>!x.Failed) && online.Sum(x=>x.Rows.Length)==3 && calls==4,"busca e deduplicação de fabricantes");
            Check(online.Single(x=>x.Source.Kind=="amd").Rows.Single().Version=="23.3.3","versão do sistema");
            Check(online.Single(x=>x.Source.Kind=="acer").Rows.Single().Zip!.EndsWith("?a=1&b=2"),"ZIP oficial");
            var cached=await VendorCatalog.Search(plan,host,false,root.FullName,Get,default);
            Check(cached.Sum(x=>x.Rows.Length)==3 && calls==4,"cache offline");
            var failed=await VendorCatalog.Search(plan,host,true,Path.Combine(root.FullName,"partial"),
                (url,ct)=>url.Contains("amd.com")?throw new HttpRequestException("simulado"):Get(url,ct),default);
            Check(failed.Count(x=>x.Failed)==1 && failed.Where(x=>!x.Failed).Sum(x=>x.Rows.Length)==2 && failed.Single(x=>x.Failed).Status.Contains("offline"),"falha isolada");
            Console.WriteLine("Fabricantes OK · identificação, versões, ZIP, cache e falha parcial simulada");
        }finally{root.Delete(true);}
    }
}
