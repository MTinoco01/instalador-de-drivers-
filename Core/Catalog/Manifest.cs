using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Core;

public record Signed(string Protected,string Payload,string Signature);
public record Manifest<T>(int Schema,long Revision,DateTimeOffset IssuedUtc,DateTimeOffset ExpiresUtc,string Resource,T Data);
public static class Manifests
{
    public static readonly JsonSerializerOptions Wire=new(JsonSerializerDefaults.Web) {
        MaxDepth=32,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive=false,AllowDuplicateProperties=false,
        Converters={new JsonStringEnumConverter(allowIntegerValues:false)}
    };
    const string KeyName="Atualizador.Catalog.ES256.v1";
    public static ECDsa LocalKey()
    {
        using var key=CngKey.Exists(KeyName)?CngKey.Open(KeyName):CngKey.Create(CngAlgorithm.ECDsaP256,KeyName,
            new CngKeyCreationParameters{ExportPolicy=CngExportPolicies.None,KeyUsage=CngKeyUsages.Signing});
        return new ECDsaCng(key);
    }
    static string Encode(byte[] b)=>Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_');
    static byte[] Decode(string s)
    {
        var b=Convert.FromBase64String(s.Replace('-','+').Replace('_','/')+new string('=',(4-s.Length%4)%4));
        if(Encode(b)!=s) throw new CryptographicException("Base64url inválido.");
        return b;
    }
    static string Header(ECDsa key)=>Encode(JsonSerializer.SerializeToUtf8Bytes(new {
        alg="ES256",kid=Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo())),typ="atualizador+jws"}));
    public static Signed Sign<T>(ECDsa key,long revision,string resource,T data,DateTimeOffset now)
    {
        if(key.KeySize!=256 || revision<1) throw new CryptographicException();
        string h=Header(key),p=Encode(JsonSerializer.SerializeToUtf8Bytes(new Manifest<T>(1,revision,now,now.AddHours(24),resource,data),Wire));
        return new(h,p,Encode(key.SignData(Encoding.ASCII.GetBytes(h+"."+p),HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
    }
    public static Manifest<T> Verify<T>(ECDsa pinned,Signed s,string resource,long minimum,DateTimeOffset now)
    {
        if(pinned.KeySize!=256 || s.Protected!=Header(pinned) ||
           !pinned.VerifyData(Encoding.ASCII.GetBytes(s.Protected+"."+s.Payload),Decode(s.Signature),
                HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) throw new CryptographicException("Assinatura inválida.");
        var m=JsonSerializer.Deserialize<Manifest<T>>(Decode(s.Payload),Wire)??throw new InvalidDataException();
        if(m.Schema!=1 || m.Resource!=resource || m.Revision<Math.Max(1,minimum) || m.IssuedUtc>now.AddMinutes(2) ||
            m.ExpiresUtc<=now || m.ExpiresUtc<=m.IssuedUtc || m.ExpiresUtc-m.IssuedUtc>TimeSpan.FromHours(24))
            throw new InvalidDataException("Manifesto expirado, antigo ou incompatível.");
        return m;
    }
    public static string Hash<T>(T value)=>Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value,Wire)));
    public static void Atomic(string path,byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes);f.Flush(true);}
        File.Move(tmp,path,true);
    }
    // Uma publicação lê todos os alvos e revogações da mesma transação SQLite.
    public static TResult Publish<TResult>(Func<ECDsa,long,CatalogView,TResult> action,ECDsa? supplied=null,string prefix="")
    {
        string root=Storage.UserRoot;
        Directory.CreateDirectory(root);
        using var gate=new FileStream(Path.Combine(root,"publish.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var view=Catalog.Read();
        using var owned=supplied==null?LocalKey():null;
        var key=supplied??owned!;
        string hash=Hash(view),file=Path.Combine(root,prefix+"revision.txt");
        long revision=1;
        if(File.Exists(file))
        {
            var fields=File.ReadAllLines(file);
            revision=checked(long.Parse(fields[0],System.Globalization.CultureInfo.InvariantCulture)+(fields[1]==hash?0:1));
        }
        Atomic(file,Encoding.UTF8.GetBytes(revision+"\n"+hash));
        Atomic(Path.Combine(root,prefix+"catalog-public.der"),key.ExportSubjectPublicKeyInfo());
        return action(key,revision,view);
    }
}

