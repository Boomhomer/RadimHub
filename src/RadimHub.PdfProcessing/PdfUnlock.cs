namespace RadimHub.PdfProcessing;

/// <summary>
/// Scribe 0.4.0: opens a password-protected PDF with a known password and saves an unlocked copy to a new file.
/// The password is never persisted; the original PDF is never modified.
/// </summary>
public static class PdfUnlock
{
    public static Task<string> UnlockToFolderAsync(string source, string folder, string password, CancellationToken cancellation = default)
    {
        if (string.IsNullOrEmpty(password))
            throw new PdfException(PdfErrorCode.Password, "Zadejte heslo pro otevření PDF.");
        return Task.Run(async () =>
        {
            cancellation.ThrowIfCancellationRequested();
            using var pdf = new PdfDocument(source, password);
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string target = Path.Combine(folder, OutputFile.Unique(Path.GetFileNameWithoutExtension(source) + "_odemceno", ".pdf", taken));
            await SaveUnlockedAsync(pdf, target, cancellation);
            return target;
        }, CancellationToken.None);
    }

    public static Task UnlockToFileAsync(string source, string targetPath, string password, CancellationToken cancellation = default)
    {
        if (string.IsNullOrEmpty(password))
            throw new PdfException(PdfErrorCode.Password, "Zadejte heslo pro otevření PDF.");
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
            throw new PdfException(PdfErrorCode.Write, "Původní PDF se nikdy nepřepisuje. Zvolte jiný název souboru.");
        return Task.Run(async () =>
        {
            cancellation.ThrowIfCancellationRequested();
            using var pdf = new PdfDocument(source, password);
            await SaveUnlockedAsync(pdf, targetPath, cancellation);
        }, CancellationToken.None);
    }

    private static Task SaveUnlockedAsync(PdfDocument source, string target, CancellationToken cancellation) =>
        OutputFile.WriteAsync(target, "PDF", output =>
        {
            cancellation.ThrowIfCancellationRequested();
            Pdfium.EnsureInitialized();
            nint newDoc;
            lock (Pdfium.Gate) newDoc = Pdfium.FPDF_CreateNewDocument();
            if (newDoc == 0) throw new PdfException(PdfErrorCode.Unexpected, "Nové PDF nelze vytvořit.");
            try
            {
                source.ImportInto(newDoc, 0);
                cancellation.ThrowIfCancellationRequested();
                PdfDocument.SaveCopy(newDoc, output);
            }
            finally
            {
                lock (Pdfium.Gate) Pdfium.FPDF_CloseDocument(newDoc);
            }
            return Task.CompletedTask;
        });
}
