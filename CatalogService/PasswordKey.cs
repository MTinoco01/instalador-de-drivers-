using Core;
using System.Security.Cryptography;

internal static class PasswordKey
{
    static char[] Read(string prompt)
    {
        Console.Write(prompt);
        if(Console.IsInputRedirected) return (Console.ReadLine()??"").ToCharArray();
        var buffer=new List<char>();
        while(true)
        {
            var k=Console.ReadKey(true);
            if(k.Key==ConsoleKey.Enter)break;
            if(k.Key==ConsoleKey.Backspace && buffer.Count>0)buffer.RemoveAt(buffer.Count-1);
            else if(!char.IsControl(k.KeyChar) && buffer.Count<512)buffer.Add(k.KeyChar);
        }
        Console.WriteLine();
        var result=buffer.ToArray();buffer.Clear();return result;
    }
    // v1 = salt de 16 bytes, nonce de 12, tag de 16 e X/Y/D cifrados (32 bytes cada).
    static AesGcm Cipher(char[] secret,byte[] data)
    {
        byte[] material=Rfc2898DeriveBytes.Pbkdf2(secret.AsSpan(),data.AsSpan(0,16),600000,HashAlgorithmName.SHA256,32);
        try{return new AesGcm(material,16);}finally{CryptographicOperations.ZeroMemory(material);}
    }
    public static ECDsa Open()
    {
        var path=Path.Combine(Storage.UserRoot,"password-private.v1");
        using var gate=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var secret=Read(File.Exists(path)?"Senha do catálogo: ":"Nova senha do catálogo (mínimo 16 caracteres): ");
        var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        try
        {
            if(secret.Length<16)throw new ArgumentException("Senha curta.");
            if(File.Exists(path))
            {
                byte[] data=File.ReadAllBytes(path);
                if(data.Length!=140)throw new CryptographicException();
                byte[] raw=new byte[96];
                try {
                    using var aes=Cipher(secret,data);
                    aes.Decrypt(data.AsSpan(16,12),data.AsSpan(44),data.AsSpan(28,16),raw);
                    byte[] scalar=raw[64..];
                    try { key.ImportParameters(new ECParameters{Curve=ECCurve.NamedCurves.nistP256,
                        Q=new ECPoint{X=raw[..32],Y=raw[32..64]},D=scalar}); }
                    finally {CryptographicOperations.ZeroMemory(scalar);}
                } finally {CryptographicOperations.ZeroMemory(raw);}
            }
            else
            {
                var repeat=Read("Repita a senha: ");
                try{if(!secret.SequenceEqual(repeat))throw new ArgumentException("Senhas diferentes.");}
                finally{Array.Clear(repeat);}
                byte[] data=new byte[140],raw=new byte[96];
                RandomNumberGenerator.Fill(data.AsSpan(0,28));
                var param=key.ExportParameters(true);
                try {
                    param.Q.X!.CopyTo(raw,0);param.Q.Y!.CopyTo(raw,32);param.D!.CopyTo(raw,64);
                    using var aes=Cipher(secret,data);
                    aes.Encrypt(data.AsSpan(16,12),raw,data.AsSpan(44),data.AsSpan(28,16));
                    Manifests.Atomic(path,data);
                } finally {CryptographicOperations.ZeroMemory(raw);CryptographicOperations.ZeroMemory(param.D!);}
            }
            return key;
        }
        catch{key.Dispose();throw;}
        finally{Array.Clear(secret);}
    }
}

