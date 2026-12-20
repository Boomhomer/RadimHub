internal static partial class Suite
{
    // Two small ZIP64 records separated by a virtual payload. No data or disk allocation in the gap.
    private sealed class GapStream(byte[] image, int split, long gap) : Stream
    {
        public override long Length => image.Length + gap;
        public override long Position { get; set; }
        public override bool CanSeek => true;
        public override bool CanRead => true;
        public override bool CanWrite => false;
        public override int Read(byte[] buffer, int offset, int count)
        {
            long index = Position >= split+gap ? Position-gap : Position;
            if (Position >= split && Position < split+gap)
            {
                count = (int)Math.Min(count,split+gap-Position);
                Array.Clear(buffer,offset,count);
            }
            else
            {
                count = (int)Math.Min(count,(Position < split ? split : image.Length)-index);
                image.AsSpan((int)index,count).CopyTo(buffer.AsSpan(offset));
            }
            Position += count;
            return count;
        }
        public override void Flush() { }
        public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    static void LargeOffsets()
    {
        const long gap = 1L << 32;
        var a = Fixture(wide:true);
        var b = Fixture("b",wide:true);
        const int record = 60, directory = 75;
        byte[] image = [..a[..record],..b[..record],..a[record..(record+directory)],..b[record..]];
        static void Set(byte[] bytes,int i,long value) => BitConverter.TryWriteBytes(bytes.AsSpan(i),value);
        int start = 2*record, end = start+2*directory;
        foreach (int i in new[]{35,43,start+51,start+59}) Set(image,i,gap+9);
        Set(image,start+directory+67,gap+record);
        Set(image,end+24,2);
        Set(image,end+32,2);
        Set(image,end+40,2*directory);
        Set(image,end+48,gap+start);
        Set(image,end+64,gap+end);
        using var stream = new GapStream(image,record,gap);
        var entries = new Preflight(stream,new(),null,default).Read();
        Check(entries[0].Size == gap+9 && entries[1].DataOffset == gap+record+51);
        Set(image,start+directory+67,gap+record-1);
        Reject(() => new Preflight(stream,new(),null,default).Read());
    }
}
