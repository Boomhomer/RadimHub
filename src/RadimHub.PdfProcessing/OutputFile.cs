namespace RadimHub.PdfProcessing;

/// <summary>Writes one result under a temporary name in the output folder; an existing file is never overwritten.</summary>
internal static class OutputFile
{
    /// <summary>The wanted name, or the first free one with " (2)", " (3)", …</summary>
    public static string Unique(string wanted, string extension, HashSet<string> taken)
    {
        string name = wanted + extension;
        for (int i = 2; !taken.Add(name); i++) name = $"{wanted} ({i}){extension}";
        return name;
    }

    /// <param name="kind">Obrázek or PDF, the subject of the error message.</param>
    public static async Task WriteAsync(string target, string kind, Func<FileStream, Task> write)
    {
        string temp = Path.Combine(Path.GetDirectoryName(target)!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            try
            {
                await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    await write(output);
                    output.Flush(true);
                }
                File.Move(temp, target, overwrite: false);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new PdfException(PdfErrorCode.Write, $"{kind} {Path.GetFileName(target)} nelze uložit. {Reason(e, target)}", e);
        }
    }

    private static string Reason(Exception e, string target) => e switch
    {
        DirectoryNotFoundException => "Výstupní složka neexistuje.",
        UnauthorizedAccessException => "Do výstupní složky nelze zapisovat.",
        { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) } => "Na disku došlo místo.",
        _ when File.Exists(target) => "Soubor s tímto názvem už existuje.",
        _ => e.Message
    };
}
