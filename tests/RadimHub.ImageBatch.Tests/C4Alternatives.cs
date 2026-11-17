using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using RadimHub.ImageProcessing;
using static Program;

internal static class C4Alternatives
{
    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("C4c native lab: path check then ordinary replacement loses a late source alias", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("source.png"); string target = t.PathOf("target.png"); File.WriteAllText(target, "old target");
            string before = C4Tests.Hash(source), nonce = C4Children.Own(t.Root);
            using var sourcePin = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var directory = WindowsFileSafety.Open(t.Root, WindowsFileSafety.Read, 3, 3, WindowsFileSafety.Backup);
            using var temporary = new BatchTemporary(t.Root, transactional: false); temporary.Stream.Write([7, 8, 9]); temporary.Stream.Flush(true);
            Check((await C4Children.Invoke("--c4-child-swap", t.Root, nonce, target, source)).Contains("SWAP=1", StringComparison.Ordinal));
            int error = WindowsFileSafety.Rename(temporary.Stream.SafeFileHandle, directory, target, overwrite: true);
            if (error == 0) { temporary.State = PublicationState.Published; temporary.Stream.Dispose(); }
            Check(error == 0 && C4Tests.Hash(source) == before && C4Tests.Hash(target) != before);
            Evidence.Add(new { test = "native-counterexample-check-replace", nativeError = error, sourceBytesPreserved = true, lateAliasReplaced = true, productionCandidateAccepted = false });
        });
        foreach (bool posix in new[] { false, true })
        await test("C4c native lab: guarded target and " + (posix ? "FileRenameInfoEx POSIX" : "ordinary rename"), async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("source.png"), target = t.PathOf("target.png"); File.WriteAllText(target, "old target");
            string before = C4Tests.Hash(target), nonce = C4Children.Own(t.Root);
            using var targetPin = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var temporary = new BatchTemporary(t.Root, transactional: false); temporary.Stream.Write([7, 8, 9]); temporary.Stream.Flush(true);
            Check((await C4Children.Invoke("--c4-child-swap", t.Root, nonce, target, source)).Contains("SWAP=0", StringComparison.Ordinal));
            int error = RenameFlags(temporary.Stream.SafeFileHandle, target, posix ? 22 : 3, posix ? 3 : 1);
            if (error == 0) temporary.State = PublicationState.Published;
            Check(error != 0 && C4Tests.Hash(target) == before, "This platform changed the observed guard interaction; review required");
            Evidence.Add(new { test = "native-guard-interaction", posix, nativeError = error, targetUnchanged = true, productionCandidateAccepted = false });
        });
        await test("C4c native lab: record ReplaceFile behavior against a pinned source alias", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("source.png"), target = t.PathOf("target.png"), replacement = t.PathOf("replacement.png");
            string before = C4Tests.Hash(source); File.WriteAllText(replacement, "new content"); Check(Link(target, source));
            using var pin = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
            bool replaced = ReplaceFileW(target, replacement, t.PathOf("backup.png"), 0, IntPtr.Zero, IntPtr.Zero); int error = replaced ? 0 : Marshal.GetLastWin32Error();
            string sourceAfter = C4Tests.Hash(source), aliasAfter = C4Tests.Hash(target);
            Check(sourceAfter == before, "Synthetic source bytes changed; candidate is unsafe");
            Evidence.Add(new { test = "native-ReplaceFile-source-guard", replaced, nativeError = error, sourceUnchanged = sourceAfter == before,
                lateAliasReplaced = aliasAfter != before, fullRollbackProtocolProven = false, productionCandidateAccepted = false });
            await Task.CompletedTask;
        });
    }
    internal static bool Link(string path, string existing) => CreateHardLinkW(path, existing, IntPtr.Zero);
    private static int RenameFlags(SafeFileHandle file, string path, int kind, int flags)
    {
        byte[] name = Encoding.Unicode.GetBytes(path); byte[] data = new byte[22 + name.Length];
        BitConverter.GetBytes(flags).CopyTo(data, 0); BitConverter.GetBytes(name.Length).CopyTo(data, 16); name.CopyTo(data, 20);
        return SetFileInformationByHandle(file, kind, data, (uint)data.Length) ? 0 : Marshal.GetLastWin32Error();
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, byte[] data, uint length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CreateHardLinkW(string path, string existing, IntPtr security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ReplaceFileW(string target, string replacement, string backup, uint flags, IntPtr exclude, IntPtr reserved);
}
