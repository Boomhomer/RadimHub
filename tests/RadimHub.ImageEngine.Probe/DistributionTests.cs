using System.Buffers.Binary;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace RadimHub.ImageEngine.Probe;

internal static class DistributionTests
{
    internal static Task Register(ProbeSuite tests) => tests.Run("distribution: native PE imports and exact bundled binary fingerprint", () =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Magick.Native-Q8-x64.dll");
        if (!File.Exists(path))
            path = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native", "Magick.Native-Q8-x64.dll");
        Check.That(File.Exists(path), "The native DLL is missing from the runtime output");
        using var file = File.OpenRead(path);
        using var pe = new PEReader(file);
        var header = pe.PEHeaders.PEHeader ?? throw new InvalidDataException("Native binary has no PE header");
        Check.That(header.Magic == PEMagic.PE32Plus && pe.PEHeaders.CoffHeader.Machine == Machine.Amd64,
            "Native binary is not x64 PE32+");
        var imports = new List<string>();
        int table = header.ImportTableDirectory.RelativeVirtualAddress;
        for (int entry = 0; entry < 128; entry++)
        {
            var descriptor = pe.GetSectionData(table + entry * 20).GetContent(0, 20).AsSpan();
            if (descriptor.IndexOfAnyExcept((byte)0) < 0) break;
            int nameAddress = BinaryPrimitives.ReadInt32LittleEndian(descriptor[12..]);
            var nameData = pe.GetSectionData(nameAddress).GetContent().AsSpan();
            int end = nameData.IndexOf((byte)0);
            Check.That(end is > 0 and < 256, "Invalid PE import name");
            imports.Add(System.Text.Encoding.ASCII.GetString(nameData[..end]));
        }
        string[] expected = ["KERNEL32.dll", "USER32.dll", "ADVAPI32.dll", "api-ms-win-core-synch-l1-2-0.dll"];
        Check.That(imports.Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(expected.Order(StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase), "Unexpected native imports: " + string.Join(", ", imports));
        file.Position = 0;
        return new { nativeFile = Path.GetFileName(path), bytes = file.Length,
            sha256 = Convert.ToHexString(SHA256.HashData(file)), imports,
            note = "Direct PE imports only; published smoke test covers actual codec loading on this host, not a clean Windows VM." };
    });
}
