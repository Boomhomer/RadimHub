using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record VerifiedXml(string Hash, long Bytes, long Nodes, int Paths);

/// <summary>One instance per operation. Consumers can poll without running caller code on a pipe pump.</summary>
public sealed class WorkerProgress
{
    private string? root;
    private long bytes;
    private long parsed;
    private long rootTimestamp;
    public string? ProvisionalRoot => Volatile.Read(ref root);
    public long Bytes => Interlocked.Read(ref bytes);
    public long ParsedBytes => Interlocked.Read(ref parsed);
    internal void ReportParsed(long value) => Interlocked.Exchange(ref parsed,value);
    internal long RootTimestamp => Interlocked.Read(ref rootTimestamp);
    internal void BeginAttempt()
    {
        Volatile.Write(ref root,null);
        Interlocked.Exchange(ref rootTimestamp,0);
        Interlocked.Exchange(ref bytes,0);
        Interlocked.Exchange(ref parsed,0);
    }
    internal void ReportRoot(string value)
    {
        Interlocked.Exchange(ref rootTimestamp,Stopwatch.GetTimestamp());
        Volatile.Write(ref root,value);
    }
    internal void ReportBytes(long value) => Interlocked.Exchange(ref bytes,value);
}

public sealed partial class WorkerClient
{
    private readonly string executable;
    public WorkerClient(string trustedExecutable)
    {
        if (!Path.IsPathFullyQualified(trustedExecutable)) throw new ArgumentException("Absolute worker path required");
        executable = trustedExecutable;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint Priority, Scheduling;
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(nint attributes, nint name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, ref ExtendedLimits info, int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    public async Task<VerifiedXml> AnalyzeAsync(Stream snapshot, AcquisitionLimits limits,
        Action<AcquisitionProgress>? progress = null, CancellationToken cancellation = default, WorkerProgress? live = null)
    {
        ValidateInput(snapshot);
        var state = live ?? new WorkerProgress();
        state.BeginAttempt();
        var result = await ExchangeAsync(snapshot,limits,state,cancellation).ConfigureAwait(false);
        progress?.Invoke(new("Validating",state.Bytes,state.ProvisionalRoot));
        cancellation.ThrowIfCancellationRequested();
        return result;
    }

    private static void ValidateInput(Stream snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.GetType()!=typeof(MemoryStream) && snapshot.GetType()!=typeof(FileStream))
            throw new ArgumentException("A concrete memory stream or seekable snapshot file is required",nameof(snapshot));
        if (!snapshot.CanRead || !snapshot.CanSeek) throw new ArgumentException("Unreadable snapshot",nameof(snapshot));
        if (snapshot is FileStream file)
        {
            if (!Path.IsPathFullyQualified(file.Name) || file.Name.StartsWith(@"\\") ||
                new DriveInfo(Path.GetPathRoot(file.Name)!).DriveType != DriveType.Fixed)
                throw new ArgumentException("A named local snapshot file is required",nameof(snapshot));
            Paths.CheckLinks(file.Name);
        }
    }

    private async Task<VerifiedXml> ExchangeAsync(Stream snapshot, AcquisitionLimits limits,
        WorkerProgress progress, CancellationToken cancellation, WorkerExchange? mapping=null)
    {
        limits.Validate();
        cancellation.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(limits.WorkerTime);
        using var job = CreateJobObjectW(0,0);
        var settings = new ExtendedLimits { Flags = 0x100 | 0x2000, ProcessMemory = (nuint)limits.WorkerMiB << 20 };
        if (job.IsInvalid || !SetInformationJobObject(job,9,ref settings,Marshal.SizeOf<ExtendedLimits>()))
            throw new Win32Exception();
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(executable)! };
        // The worker receives no caller-supplied environment secrets.
        start.Environment.Clear();
        start.Environment["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        using var child = Process.Start(start) ?? throw new IOException("WorkerStart");
        Task? exchange = null;
        try
        {
            if (!AssignProcessToJobObject(job,child.SafeHandle)) throw new Win32Exception();
            using var watchdog = deadline.Token.Register(job.Dispose);
            byte[] header = new byte[28];
            System.Text.Encoding.ASCII.GetBytes(mapping?.Magic??"RHB1").CopyTo(header,0);
            RandomNumberGenerator.Fill(header.AsSpan(4,16));
            BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(20),limits.XmlBytes);
            async Task<(string Hash,long Bytes)> Send()
            {
                using var pipe = child.StandardInput.BaseStream;
                await pipe.WriteAsync(header,deadline.Token).ConfigureAwait(false);
                if (mapping!=null) await pipe.WriteAsync(mapping.RequestBytes,deadline.Token).ConfigureAwait(false);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long total = 0, reported = 0;
                byte[] buffer = new byte[65536];
                int n;
                while ((n = await snapshot.ReadAsync(buffer,deadline.Token).ConfigureAwait(false)) > 0)
                {
                    if (n > limits.XmlBytes-total) throw new InvalidDataException("XmlBytes");
                    total += n;
                    hash.AppendData(buffer,0,n);
                    await pipe.WriteAsync(buffer.AsMemory(0,n),deadline.Token).ConfigureAwait(false);
                    if (total-reported >= 8<<20)
                    {
                        reported = total;
                        progress.ReportBytes(total);
                    }
                }
                progress.ReportBytes(total);
                return (Convert.ToHexString(hash.GetHashAndReset()),total);
            }
            async Task<VerifiedXml> Receive()
            {
                var pipe = child.StandardOutput.BaseStream;
                if (mapping!=null) return await mapping.Receive(pipe,header,limits.XmlBytes,progress,deadline.Token).ConfigureAwait(false);
                byte[] frame = new byte[21];
                await pipe.ReadExactlyAsync(frame,deadline.Token).ConfigureAwait(false);
                if (!frame.AsSpan(0,20).SequenceEqual(header.AsSpan(0,20)) || frame[20] is 0 or > 192)
                    throw new InvalidDataException("WorkerProtocol");
                byte[] name = new byte[frame[20]];
                await pipe.ReadExactlyAsync(name,deadline.Token).ConfigureAwait(false);
                string rootName = new UTF8Encoding(false,true).GetString(name);
                try { System.Xml.XmlConvert.VerifyNCName(rootName); }
                catch (System.Xml.XmlException) { throw new InvalidDataException("WorkerProtocol"); }
                progress.ReportRoot(rootName);
                byte[] reply = new byte[52];
                await pipe.ReadExactlyAsync(reply,deadline.Token).ConfigureAwait(false);
                long bytes = BinaryPrimitives.ReadInt64LittleEndian(reply.AsSpan(32));
                long nodes = BinaryPrimitives.ReadInt64LittleEndian(reply.AsSpan(40));
                int paths = BinaryPrimitives.ReadInt32LittleEndian(reply.AsSpan(48));
                if (bytes < 1 || bytes > limits.XmlBytes || nodes is < 1 or > 100_000_000 ||
                    paths is < 1 or > 8192 || paths > nodes || await pipe.ReadAsync(frame.AsMemory(0,1),deadline.Token) != 0)
                    throw new InvalidDataException("WorkerProtocol");
                return new(Convert.ToHexString(reply,0,32),bytes,nodes,paths);
            }
            var send = Task.Run(Send);
            var receive = Task.Run(Receive);
            exchange = Task.WhenAll((Task)send,receive);
            var first = await Task.WhenAny(send,receive).WaitAsync(deadline.Token).ConfigureAwait(false);
            try { await first.ConfigureAwait(false); }
            catch (IOException) when (mapping!=null && first==send && !deadline.IsCancellationRequested && child.WaitForExit(500))
            {
                // The worker can report a quota before consuming all XML. Prefer its bounded diagnostic.
                await receive.WaitAsync(deadline.Token).ConfigureAwait(false);
                throw;
            }
            await exchange.WaitAsync(deadline.Token).ConfigureAwait(false);
            await child.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            var sent = await send;
            var result = await receive;
            if (child.ExitCode != 0 || result.Hash != sent.Hash || result.Bytes != sent.Bytes)
                throw new InvalidDataException("WorkerIdentity");
            return result;
        }
        catch (Exception) when (deadline.IsCancellationRequested)
        {
            cancellation.ThrowIfCancellationRequested();
            throw new TimeoutException("WorkerTimeout");
        }
        catch (IOException) when (!deadline.IsCancellationRequested)
        {
            // A resource denial can close either pipe first. Preserve the bounded exit diagnostic.
            if (child.WaitForExit(500))
            {
                if (child.ExitCode == 77) throw new InvalidDataException("WorkerMemory");
                if (child.ExitCode == 78) throw new InvalidDataException("WorkerRejected");
                if (child.ExitCode == 79) throw new InvalidDataException("OutputBudget");
            }
            throw;
        }
        finally
        {
            job.Dispose();
            if (!child.HasExited)
            {
                try { child.Kill(); } catch (InvalidOperationException) when (child.HasExited) { }
            }
            await child.WaitForExitAsync().ConfigureAwait(false);
            await deadline.CancelAsync().ConfigureAwait(false);
            if (exchange != null) { try { await exchange.ConfigureAwait(false); } catch { /* observed by owner */ } }
        }
    }
}
