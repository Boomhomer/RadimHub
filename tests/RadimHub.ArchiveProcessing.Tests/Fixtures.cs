using System.IO.Compression;
using System.Text;
using RadimHub.ArchiveProcessing;

internal static partial class Suite
{
    static byte[] Field(ushort tag, params byte[] data) =>
        [..BitConverter.GetBytes(tag), ..BitConverter.GetBytes((ushort)data.Length), ..data];

    static byte[] Raw(byte[] data)
    {
        using var s = new MemoryStream();
        using (var d = new DeflateStream(s,CompressionLevel.Optimal,true)) d.Write(data);
        return s.ToArray();
    }

    // Independent wire generator, deliberately permits contradictory fields.
    static byte[] Fixture(string name = "a", byte[]? data = null, byte[]? raw = null, ushort flags = 2048,
        ushort method = 0, byte[]? extra = null, byte[]? compressed = null, uint? length = null,
        bool wide = false, bool signature = true, uint attrs = 0, uint? crc = null, int prefix = 0, int gap = 0)
    {
        data ??= "123456789"u8.ToArray();
        raw ??= Encoding.UTF8.GetBytes(name);
        compressed ??= method == 8 ? Raw(data) : data;
        extra ??= [];
        uint check = crc ?? Checksum.Of(data);
        uint size = length ?? (uint)data.Length;
        uint packed = (uint)compressed.Length;
        bool desc = (flags & 8) != 0;
        using var s = new MemoryStream();
        using var w = new BinaryWriter(s);
        void Header(bool central)
        {
            byte[] x = extra;
            if (wide && (central || !desc))
            {
                byte[] values = [..BitConverter.GetBytes((long)size), ..BitConverter.GetBytes((long)packed)];
                if (central) values = [..values, ..BitConverter.GetBytes((long)prefix)];
                x = [..Field(1,values), ..extra];
            }
            w.Write(central ? 0x02014b50 : 0x04034b50);
            if (central) w.Write((ushort)45);
            w.Write((ushort)(wide ? 45 : 20));
            w.Write(flags);
            w.Write(method);
            w.Write(0x58210000u); // 2024-01-01 local
            w.Write(!central && desc ? 0u : check);
            w.Write(!central && desc ? 0u : wide ? uint.MaxValue : packed);
            w.Write(!central && desc ? 0u : wide ? uint.MaxValue : size);
            w.Write((ushort)raw.Length);
            w.Write((ushort)x.Length);
            if (central)
            {
                w.Write(new byte[6]);
                w.Write(attrs);
                w.Write(wide ? uint.MaxValue : (uint)prefix);
            }
            w.Write(raw);
            w.Write(x);
        }
        w.Write(new byte[prefix]);
        Header(false);
        w.Write(compressed);
        if (desc)
        {
            if (signature) w.Write(0x08074b50);
            w.Write(check);
            if (wide) { w.Write((long)packed); w.Write((long)size); }
            else { w.Write(packed); w.Write(size); }
        }
        w.Write(new byte[gap]);
        long cd = s.Position;
        Header(true);
        long bytes = s.Position-cd;
        if (wide)
        {
            long pos = s.Position;
            w.Write(0x06064b50); w.Write(44L); w.Write(0x002d002d); w.Write(0L);
            w.Write(1L); w.Write(1L); w.Write(bytes); w.Write(cd);
            w.Write(0x07064b50); w.Write(0); w.Write(pos); w.Write(1);
        }
        w.Write(0x06054b50); w.Write(0); w.Write(wide ? -1 : 0x10001);
        w.Write(wide ? -1 : (int)bytes); w.Write(wide ? -1 : (int)cd); w.Write((ushort)0);
        return s.ToArray();
    }

    static string Save(byte[] b)
    {
        string path = $"{Guid.NewGuid():N}.bin";
        File.WriteAllBytes(path,b);
        return path;
    }
    static void CheckZip(byte[] b, Limits? limits = null, int? page = null)
    {
        using var session = ZipSession.Open(Save(b),limits,page);
        session.Verify();
    }
}
