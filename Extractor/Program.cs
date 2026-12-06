using Core;
if(args.Length!=1 || args[0] is not ("cab" or "zip")) return 2;
try
{
    string dir=Environment.CurrentDirectory;
    Archives.Extract(Path.Combine(dir,"source."+args[0]),Path.Combine(dir,"expanded"));
    return 0;
}
catch {return 1;}
