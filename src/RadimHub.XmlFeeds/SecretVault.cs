using System.Security.Cryptography;
using System.Text.Json;

namespace RadimHub.XmlFeeds;

public sealed class SecretVault
{
    private readonly string directory;
    public SecretVault(FeedCatalog catalog) => directory = Paths.DirectoryUnder(catalog.Root,"secrets");
    public Guid Store(SourceSecret secret)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(secret);
        try
        {
            Policy.Check(plain.Length <= 32768);
            byte[] cipher = ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
            var id = Guid.NewGuid();
            using var output = new FileStream(Path.Combine(directory,id.ToString("N")+".dpapi"),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            output.Write(cipher);
            output.Flush(true);
            return id;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    internal void RemoveUnreferenced(Guid id)
    {
        string file = Path.Combine(directory,id.ToString("N")+".dpapi");
        Paths.CheckLinks(file);
        File.Delete(file);
    }
    internal SourceSecret Get(Guid id)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string file = Path.Combine(directory,id.ToString("N")+".dpapi");
        Paths.CheckLinks(file);
        using var input = File.OpenRead(file);
        if (input.Length > 65536) throw new InvalidDataException("InvalidSecret");
        byte[] cipher = new byte[(int)input.Length];
        input.ReadExactly(cipher);
        byte[] plain = ProtectedData.Unprotect(cipher,null,DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<SourceSecret>(plain) ?? throw new InvalidDataException("InvalidSecret"); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
