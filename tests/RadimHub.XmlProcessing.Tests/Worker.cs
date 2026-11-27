using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using RadimHub.XmlProcessing;

internal static class Worker
{
    internal static void Run()
    {
        try
        {
            using var input = Console.OpenStandardInput();
            var result = XmlEngine.Analyze(input);
            Console.WriteLine(result.Sha256);
        }
        catch (OutOfMemoryException) { Environment.ExitCode = 77; }
        catch (XmlProcessingException) { Environment.ExitCode = 78; }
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

    internal static void Check(string mode)
    {
        const uint processMemory = 0x100, killOnClose = 0x2000;
        using var job = CreateJobObjectW(0, 0);
        var limits = new ExtendedLimits { Flags = processMemory | killOnClose, ProcessMemory = 192 * 1024 * 1024 };
        if (job.IsInvalid || !SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<ExtendedLimits>()))
            throw new Win32Exception();
        using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "worker")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
        })!;
        try
        {
            if (!AssignProcessToJobObject(job, child.SafeHandle)) throw new Win32Exception();
            // No byte of source is released before assignment succeeds.
            var input = child.StandardInput.BaseStream;
            if (mode == "timeout")
            {
                input.Write("<r><!--"u8);
                input.Flush();
                if (child.WaitForExit(250)) throw new InvalidDataException("Expected a blocked worker");
                job.Dispose();
                if (!child.WaitForExit(5000)) throw new TimeoutException();
                return;
            }
            var send = Task.Run(() =>
            {
                try
                {
                    if (mode == "normal") input.Write("<r/>"u8);
                    else
                    {
                        input.Write("<r><!--"u8);
                        byte[] block = Enumerable.Repeat((byte)'x', 65536).ToArray();
                        for (int i = 0; i < 2048; i++) input.Write(block);
                        input.Write("--></r>"u8);
                    }
                }
                catch (IOException) when (mode == "memory") { }
                finally { input.Close(); }
            });
            if (!child.WaitForExit(60000)) throw new TimeoutException();
            send.GetAwaiter().GetResult();
            if (child.ExitCode != (mode == "memory" ? 77 : 0)) throw new InvalidDataException($"Worker {child.ExitCode}");
            Console.WriteLine($"Worker {mode}: exit {child.ExitCode}");
        }
        finally
        {
            if (!child.HasExited) child.Kill();
            child.WaitForExit();
        }
    }
}
