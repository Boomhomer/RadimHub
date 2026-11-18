using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

internal static class DistributionChecks
{
    internal static async Task<int> VerifyReplacement(string published, string destination)
    {
        try
        {
            published=Path.GetFullPath(published);destination=Path.GetFullPath(destination);
            Program.Require(Directory.Exists(published)&&!Directory.Exists(destination)&&!File.Exists(destination),"A new replacement-test directory is required");
            Program.Require(File.Exists(Path.Combine(published,"RadimHub.ImageProcessing.Tests.exe")),"Not a published test application");
            Directory.CreateDirectory(destination);
            foreach(string file in Directory.EnumerateFiles(published,"*",new EnumerationOptions { RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint }))
            {
                string target=Path.Combine(destination,Path.GetRelativePath(published,file));Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file,target,overwrite:false);
            }
            string native=Path.Combine(destination,"Magick.Native-Q8-x64.dll");byte[] bytes=File.ReadAllBytes(native);
            string original=Convert.ToHexString(SHA256.HashData(bytes));
            Program.Require(bytes[0]==(byte)'M'&&bytes[1]==(byte)'Z'&&bytes.Length>1024,"Not a native PE image");
            // Non-executable reserved DOS-header byte. The checksum/signature
            // changes, while all native exports and codec code remain unchanged.
            bytes[0x30]^=1;File.WriteAllBytes(native,bytes);
            string modified=Convert.ToHexString(SHA256.HashData(bytes));Program.Require(original!=modified);
            var start=new ProcessStartInfo(Path.Combine(destination,"RadimHub.ImageProcessing.Tests.exe"))
            { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
            start.Environment["PATH"]=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32");
            using var process=Process.Start(start)!;Task<string> stdout=process.StandardOutput.ReadToEndAsync(),stderr=process.StandardError.ReadToEndAsync();
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2)); }
            catch (TimeoutException) { process.Kill(entireProcessTree:true);await process.WaitForExitAsync();throw; }
            string log=await stdout+await stderr;Console.Write(log);Program.Require(process.ExitCode==0,"Modified-library child failed");
            await File.WriteAllTextAsync(Path.Combine(destination,"replacement-proof.json"),JsonSerializer.Serialize(new
            { originalSha256=original,modifiedSha256=modified,allImageTestsPassed=true,nativeRebuildTested=false,
                method="Changed reserved non-code DOS byte in a private copy of the published native DLL; actual codec API scenarios run with system-only PATH." },new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine("REPLACEMENT: PASS");return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e);return 1; }
    }
}
