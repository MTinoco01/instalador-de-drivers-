using System.Runtime.InteropServices;
using System.Text;

namespace Ui;
static class MemoryModules
{
    [DllImport("kernel32.dll")]static extern uint GetSystemFirmwareTable(uint provider,uint id,byte[]? data,uint size);
    public static string Read(){
        const uint provider=0x52534D42;
        uint size=GetSystemFirmwareTable(provider,0,null,0);
        if(size<12||size>16777216)return "";
        var bytes=new byte[size];
        if(GetSystemFirmwareTable(provider,0,bytes,size)!=size)return "";
        var modules=new Dictionary<ushort,string>();
        var channels=new List<ushort[]>();
        for(int p=8;p+4<=size&&bytes[p]!=127;){
            int len=bytes[p+1];
            if(len<4||p+len>size)break;
            int end=p+len;
            while(end+1<size&&(bytes[end]!=0||bytes[end+1]!=0))end++;
            if(end+1>=size)break;
            ushort Word(int offset)=>BitConverter.ToUInt16(bytes,p+offset);
            if(bytes[p]==17&&len>=21&&Word(12) is not (0 or 65535)){
                int value=Word(12);
                double mb=value==32767&&len>=32?BitConverter.ToUInt32(bytes,p+28)&0x7fffffff:
                    (value&32768)!=0?(value&32767)/1024d:value;
                string[] names=Encoding.ASCII.GetString(bytes,p+len,end-p-len).Split('\0');
                var slot=names.ElementAtOrDefault(bytes[p+16]-1)??"Módulo";
                int speed=len>=34?Word(32):0;
                if(speed==0&&len>=23)speed=Word(21);
                modules[Word(2)]=$"{slot}    {mb/1024:F1} GiB"+(speed is >0 and <65535?$"    {speed} MT/s":"");
            }
            if(bytes[p]==37&&len>=7&&7+3*bytes[p+6]<=len)
                channels.Add(Enumerable.Range(0,bytes[p+6]).Select(i=>Word(8+3*i)).ToArray());
            p=end+2;
        }
        if(modules.Count==0)return "";
        int count=channels.Count(c=>c.Any(modules.ContainsKey));
        return "Memória instalada    "+string.Join("    ·    ",modules.Values)+"\n"+
            (count==0?"Canais de memória não informados pelo firmware.":$"Canais ocupados segundo o firmware    {count}. O modo ativo depende do controlador.");
    }
}
