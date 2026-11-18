using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadimHub.ImageProcessing;

// Optional environment probe, never required by the portable regression runner.
// Uses only harmless =1+1 in a private CSV and an empty, newly created Excel PID.
internal static class ExcelCsvProbe
{
    internal static void Run()
    {
        string root = Directory.CreateTempSubdirectory("RadimHub-ExcelCsv-").FullName;
        object? application = null, books = null, workbook = null;
        bool owned = false;
        var previous = Process.GetProcessesByName("EXCEL");
        var previousIds = previous.Select(p => p.Id).ToHashSet(); foreach (var process in previous) process.Dispose();
        try
        {
            var row = new ImageBatchCsvRow(new(Path.Combine(root, "=1+1.png"), root, 10,
                new(ImageFileFormat.Png, 1, 1, 8, false, 1, "sRGB", false), null),
                new(0, Path.Combine(root, "=1+1.png"), "", BatchItemState.Failed, null, new(ImageErrorCode.Io, "=1+1", "žluťoučký; \"text\"")), new());
            string csv = Path.Combine(root, "probe.csv");
            var result = new ImageBatchCsvExporter().SaveAsync(csv, [row]).GetAwaiter().GetResult();
            if (result.Succeeded || result.Error?.Code != ImageErrorCode.InvalidOptions || File.Exists(csv))
                throw new InvalidOperationException("Production export did not reject the formula fixture without publication.");
            // The safe exporter must no longer produce this comparison fixture.
            // Build a private, arithmetic-only CSV explicitly for Excel's parser;
            // this is test data, not a raw production export mode.
            string[] cells = Enumerable.Repeat("", 34).ToArray(); cells[15] = "=1+1";
            string header = string.Join(';', Enumerable.Range(1, 34).Select(i => "\"Column" + i + "\""));
            File.WriteAllText(csv, header + "\r\n" + string.Join(';', cells.Select(c => "\"" + c + "\"")) + "\r\n", new UTF8Encoding(true));
            string beforeHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(csv)));
            application = Activator.CreateInstance(Type.GetTypeFromProgID("Excel.Application", throwOnError: true)!)!;
            dynamic excel = application;
            GetWindowThreadProcessId((nint)(int)excel.Hwnd, out uint pid);
            books = excel.Workbooks;
            if (previousIds.Contains((int)pid) || (int)((dynamic)books).Count != 0)
                throw new InvalidOperationException("Excel instance is not a newly created empty process; existing workbooks were not touched.");
            owned = true;
            excel.Visible = false; excel.DisplayAlerts = false; excel.EnableEvents = false; excel.AskToUpdateLinks = false;
            excel.AutomationSecurity = 3; // msoAutomationSecurityForceDisable, this private instance only.
            string version = (string)excel.Version, build = Convert.ToString(excel.Build, CultureInfo.InvariantCulture);
            workbook = ((dynamic)books).Open(csv, 0, true);
            var opened = ReadCell(workbook, 16);
            ((dynamic)workbook).Close(false); Release(workbook); workbook = null;
            ((dynamic)books).OpenText(Filename: csv, Origin: 65001, DataType: 1, TextQualifier: 1,
                Tab: false, Semicolon: true, Comma: false, Space: false, Other: false);
            workbook = excel.ActiveWorkbook; var general = ReadCell(workbook, 16);
            ((dynamic)workbook).Close(false); Release(workbook); workbook = null;
            object[] fields = Enumerable.Range(1, 34).Select(i => (object)new object[] { i, 2 }).ToArray();
            ((dynamic)books).OpenText(Filename: csv, Origin: 65001, DataType: 1, TextQualifier: 1,
                Tab: false, Semicolon: true, Comma: false, Space: false, Other: false, FieldInfo: fields);
            workbook = excel.ActiveWorkbook; var text = ReadCell(workbook, 16);
            ((dynamic)workbook).Close(false); Release(workbook); workbook = null;
            string afterHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(csv)));
            Directory.CreateDirectory("TestResults/image-converter-e1a");
            File.Copy(csv, "TestResults/image-converter-e1a/excel-probe.csv", overwrite: true);
            File.WriteAllText("TestResults/image-converter-e1a/excel-probe.json", JsonSerializer.Serialize(new
            { productionExportRejected = true, productionError = result.Error, manuallyCreatedPrivateComparisonFixture = true,
                version, build, privateProcessId = pid, payload = "=1+1", defaultOpen = opened, explicitGeneralImport = general,
                explicitTextImport = text, onlyHarmlessArithmetic = true, beforeHash, afterHash, sourceCsvUnmodified = beforeHash == afterHash }, new JsonSerializerOptions { WriteIndented = true }));
            if (!general.HasFormula || general.Value != "2" || text.HasFormula || text.Value != "=1+1" || beforeHash != afterHash)
                throw new InvalidOperationException("Excel observations differ; inspect excel-probe.json, do not claim formula protection.");
        }
        finally
        {
            try { if (workbook is not null && owned) ((dynamic)workbook).Close(false); }
            finally
            {
                Release(workbook);
                try { if (application is not null && owned) ((dynamic)application).Quit(); }
                finally { Release(books); Release(application); Directory.Delete(root, true); }
            }
        }
    }
    private sealed record CellObservation(bool HasFormula, string Value, string Formula);
    private static CellObservation ReadCell(object workbook, int column)
    {
        object? sheets = null, sheet = null, cells = null, cell = null;
        try
        {
            sheets = ((dynamic)workbook).Worksheets; sheet = ((dynamic)sheets).Item[1]; cells = ((dynamic)sheet).Cells; cell = ((dynamic)cells).Item[2, column];
            return new((bool)((dynamic)cell).HasFormula, Convert.ToString(((dynamic)cell).Value2, CultureInfo.InvariantCulture) ?? "",
                Convert.ToString(((dynamic)cell).Formula, CultureInfo.InvariantCulture) ?? "");
        }
        finally { Release(cell); Release(cells); Release(sheet); Release(sheets); }
    }
    private static void Release(object? value) { if (value is not null && Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value); }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint handle, out uint process);
}
