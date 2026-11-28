using System.Buffers.Binary;
using System.IO.Compression;
using ICSharpCode.SharpZipLib.Checksum;
using ICSharpCode.SharpZipLib.Zip.Compression;

namespace RadimHub.XmlFeeds;

internal static class Archives
{
    private static void Require(bool ok) { if (!ok) throw new InvalidDataException("ArchiveInvalid"); }

    private static void DirectoryBudget(Stream input, int maximum)
    {
        // Validate the central directory before ZipArchive creates an object per entry.
        int length = (int)Math.Min(input.Length,65557);
        byte[] tail = new byte[length];
        input.Position = input.Length-length;
        input.ReadExactly(tail);
        for (int i = length-22; i >= 0; i--)
        {
            var h = tail.AsSpan(i);
            if (BinaryPrimitives.ReadUInt32LittleEndian(h)!=0x06054b50 ||
                BinaryPrimitives.ReadUInt16LittleEndian(h[20..]) != h.Length-22) continue;
            int count = BinaryPrimitives.ReadUInt16LittleEndian(h[10..]);
            long size = BinaryPrimitives.ReadUInt32LittleEndian(h[12..]);
            long offset = BinaryPrimitives.ReadUInt32LittleEndian(h[16..]);
            Require(BinaryPrimitives.ReadUInt32LittleEndian(h[4..]) == 0 && count <= maximum &&
                count == BinaryPrimitives.ReadUInt16LittleEndian(h[8..]) && count < ushort.MaxValue &&
                size <= 4*1024*1024 && offset+size == input.Length-length+i);
            input.Position = offset;
            byte[] entry = new byte[46];
            for (int j=0; j<count; j++)
            {
                input.ReadExactly(entry);
                Require(BinaryPrimitives.ReadUInt32LittleEndian(entry)==0x02014b50);
                input.Position += BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(28)) +
                    BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(30)) + BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(32));
                Require(input.Position <= offset+size);
            }
            Require(input.Position == offset+size);
            input.Position = 0;
            return;
        }
        throw new InvalidDataException("ZipDirectory");
    }

    internal static async Task Expand(Source s, Stream input, Stream output, AcquisitionLimits limits, CancellationToken token, long? diskLimit=null)
    {
        long bytes = 0;
        long compressed = input.Length;
        var crc = new Crc32();
        byte[] block = new byte[65536];
        void CheckLength(long length)
        {
            Require(length <= limits.XmlBytes && (decimal)length <= (decimal)compressed*limits.Ratio);
            if(diskLimit is long available && length>available) throw new AcquisitionException("TransferDiskBudget");
        }
        async Task Emit(int n)
        {
            token.ThrowIfCancellationRequested();
            bytes += n;
            CheckLength(bytes);
            crc.Update(new ArraySegment<byte>(block,0,n));
            await output.WriteAsync(block.AsMemory(0,n),token);
        }
        if (s.Archive == ArchiveKind.Zip)
        {
            DirectoryBudget(input,limits.Entries);
            using var zip = new ZipArchive(input,ZipArchiveMode.Read,true);
            var matches = zip.Entries.Where(e => e.Name.Length > 0 && (s.Entry == null ?
                e.Name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase) : e.FullName == s.Entry)).Take(2).ToArray();
            Require(matches.Length == 1);
            var item = matches[0];
            compressed = item.CompressedLength;
            CheckLength(item.Length);
            using var content = item.Open();
            int n;
            while ((n = await content.ReadAsync(block,token)) != 0) await Emit(n);
            Require(crc.Value == item.Crc32 && bytes == item.Length);
        }
        else
        {
            ReadGzipHeader(input);
            var inflate = new Inflater(true);
            byte[] encoded = new byte[65536];
            while (!inflate.IsFinished)
            {
                token.ThrowIfCancellationRequested();
                if (inflate.IsNeedingInput)
                {
                    int n = await input.ReadAsync(encoded,token);
                    if (n == 0) throw new EndOfStreamException();
                    inflate.SetInput(encoded,0,n);
                }
                int decoded = inflate.Inflate(block);
                if (decoded > 0) await Emit(decoded);
                else Require(inflate.IsFinished || inflate.IsNeedingInput);
            }
            input.Position -= inflate.RemainingInput;
            byte[] trailer = new byte[8];
            input.ReadExactly(trailer);
            Require(input.Position == input.Length && BinaryPrimitives.ReadUInt32LittleEndian(trailer)==crc.Value &&
                BinaryPrimitives.ReadUInt32LittleEndian(trailer.AsSpan(4))==(uint)bytes);
        }
        output.Position = 0;
        byte[] magic = new byte[4];
        int first = output.Read(magic);
        Require(!(first >= 2 && magic[0]==31 && magic[1]==139) &&
            !(first == 4 && magic[0]==80 && magic[1]==75));
        output.Position = 0;
    }

    private static void ReadGzipHeader(Stream input)
    {
        var headerCrc = new Crc32();
        int Next()
        {
            int value = input.ReadByte();
            Require(value >= 0 && input.Position <= 65536);
            headerCrc.Update(value);
            return value;
        }
        Require(Next()==31 && Next()==139 && Next()==8);
        int flags = Next();
        Require((flags & 224)==0);
        for (int i=0;i<6;i++) Next();
        if ((flags & 4)!=0)
        {
            int length = Next() | Next()<<8;
            for (int i=0;i<length;i++) Next();
        }
        if ((flags & 8)!=0) while (Next()!=0) { }
        if ((flags & 16)!=0) while (Next()!=0) { }
        if ((flags & 2)!=0)
        {
            byte[] checksum = new byte[2];
            input.ReadExactly(checksum);
            Require(BinaryPrimitives.ReadUInt16LittleEndian(checksum)==(ushort)headerCrc.Value);
        }
    }
}
