using System.Diagnostics;
using System.Reflection;
using RadimHub.ImageProcessing;
using static Program;

internal static class C4Children
{
    internal static async Task<int> Run(string[] args)
    {
        try
        {
            string root = Path.GetFullPath(args[1]), nonce = args[2];
            Check(File.ReadAllText(Path.Combine(root, ".c4-lab-owner")) == nonce, "Private test ownership marker missing");
            foreach (string path in args.Skip(3)) Check(Path.GetFullPath(path).StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase), "Outside private lab root");
            if (args[0] == "--c4-child-lock")
            {
                foreach (uint access in new[] { WindowsFileSafety.Write, WindowsFileSafety.Delete })
                {
                    try { using var handle = WindowsFileSafety.Open(args[3], access, 7, 3, 0); throw new Exception("Pinned source admitted write/delete access"); }
                    catch (IOException e) when ((e.HResult & 0xffff) == 32) { }
                }
                Console.WriteLine("LOCKS_DENIED=2"); return 0;
            }
            if (args[0] == "--c4-child-swap")
            {
                try
                {
                    File.Delete(args[3]);
                    Check(C4Alternatives.Link(args[3], args[4]));
                    Console.WriteLine("SWAP=1");
                }
                catch (IOException) { Console.WriteLine("SWAP=0"); }
                return 0;
            }
            if (args[0].StartsWith("--c4-child-publish", StringComparison.Ordinal))
            {
                using var directory = WindowsFileSafety.Open(Path.GetDirectoryName(args[4])!, WindowsFileSafety.Read, 3, 3, WindowsFileSafety.Backup);
                using var temporary = new BatchTemporary(Path.GetDirectoryName(args[4])!, transactional: false);
                using (var input = File.OpenRead(args[3])) await input.CopyToAsync(temporary.Stream);
                temporary.Stream.Flush(true);
                temporary.State = PublicationState.Uncertain;
                string renameName = args[0].EndsWith("-share", StringComparison.Ordinal) ? Path.GetRelativePath(Path.GetPathRoot(args[4])!, args[4])
                    : args[0].EndsWith("-short", StringComparison.Ordinal) ? Path.GetFileName(args[4]) : args[4];
                int error = WindowsFileSafety.Rename(temporary.Stream.SafeFileHandle, directory, renameName, overwrite: false);
                temporary.State = error == 0 ? PublicationState.Published : BatchPublication.IsUncertainError(temporary.Facts.Remote, error) ? PublicationState.Uncertain : PublicationState.NotPublished;
                Check(error is 0 or 3 or 5 or 17 or 80 or 87 or 183, "Native no-replace error: " + error);
                Console.WriteLine("RENAME=" + error);
                if (error == 0) Console.WriteLine("MATCH=" + (string.Equals(WindowsFileSafety.FinalPath(temporary.Stream.SafeFileHandle), args[4], StringComparison.OrdinalIgnoreCase) ? "1" : "0"));
                return 0;
            }
            throw new ArgumentException("Unknown child mode");
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }
    internal static async Task<string> Invoke(string mode, string root, string nonce, params string[] paths)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        string controlledCwd = Path.Combine(root, "cwd-control"); Directory.CreateDirectory(controlledCwd); info.WorkingDirectory = controlledCwd;
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase)) info.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach (string arg in new[] { mode, root, nonce }.Concat(paths)) info.ArgumentList.Add(arg);
        using var child = Process.Start(info)!;
        var stdout = child.StandardOutput.ReadToEndAsync(); var stderr = child.StandardError.ReadToEndAsync();
        try { await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60)); }
        catch (TimeoutException) { child.Kill(entireProcessTree: true); await child.WaitForExitAsync(); throw; }
        string output = await stdout + await stderr; Check(child.ExitCode == 0, output); return output;
    }
    internal static string Own(string root)
    {
        string nonce = Guid.NewGuid().ToString("N"); File.WriteAllText(Path.Combine(root, ".c4-lab-owner"), nonce); return nonce;
    }
}
