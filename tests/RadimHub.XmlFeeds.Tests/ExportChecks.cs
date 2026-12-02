using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;
using RadimHub.XmlFeeds;
using static Checks;

internal static partial class ExportChecks
{
    internal static async Task Faults(string root)
    {
        var source=ExportSources.Snapshot("faults","Syntetická kontrola chyb",[new("value","Hodnota")],
            [new("1",new Dictionary<string,ExportValue>{{"value",new("Syntetická hodnota")}})]);
        var profile=ExportProfiles.Default(source);string target=Path.Combine(root,"existing.xlsx");
        const string original="ORIGINAL SYNTHETIC FILE";await File.WriteAllTextAsync(target,original);
        using(var locked=new FileStream(target,FileMode.Open,FileAccess.Read,FileShare.None))
        {
            try{await ExportWriter.WriteAsync(source,profile,target,ExportCollision.Overwrite);throw new Exception("Expected locked target failure");}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
        }
        That(await File.ReadAllTextAsync(target)==original,"locked target remains untouched after real publication failure");
        async IAsyncEnumerable<ExportRecord> Fail([EnumeratorCancellation]CancellationToken ct)
        {await foreach(var row in source.Read(ct))yield return row;throw new IOException("SyntheticReadFailure");}
        try{await ExportWriter.WriteAsync(source with {Read=Fail},profile,target,ExportCollision.Overwrite);throw new Exception("Expected read failure");}
        catch(IOException e) when(e.Message=="SyntheticReadFailure") { }
        That(await File.ReadAllTextAsync(target)==original,"read failure preserves the previous target");
        try{await ExportWriter.WriteAsync(source,profile,Path.Combine(root,"unavailable","result.xlsx"));throw new Exception("Expected unavailable path");}
        catch(DirectoryNotFoundException) { }
        That(!Directory.EnumerateFiles(root,".radimhub-*").Any(),"real lock and read failures clean up owned temporary files");
        Console.WriteLine("PASS G5 failures: locked target, unavailable directory, source read error, original preservation and temporary cleanup");
    }

    internal static async Task Run(string root)
    {
        ExportColumn[] columns=[new("ean","EAN"),new("gtin","Dlouhý GTIN"),new("kn","KN8"),new("number","Číslo",ExportCellType.Number),
            new("precise","Přesné číslo",ExportCellType.Number),new("zero","Nula",ExportCellType.Number),new("blank","Prázdné"),
            new("text","Popis"),new("formula","Doslovný text"),new("gallery","Galerie"),new("boolean","Příznak",ExportCellType.Boolean)];
        var source=new ExportSource("test","Syntetický export",columns,Read,Count:130,Diagnostic:"SyntheticConditionalEvidence");
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {
            for(int i=0;i<130;i++) {ct.ThrowIfCancellationRequested();yield return new(i.ToString(),new Dictionary<string,ExportValue>
            { ["ean"]=new("000042"),["gtin"]=new("123456789012345678901234567890"),["kn"]=new("00112233"),["number"]=new("-12.5"),
                ["precise"]=new("1234567890123456.7"),["zero"]=new("0"),["blank"]=new(null),["text"]=new("Čeština\tUnicode\nřádek \"dva\"; _x0000_"),
                ["formula"]=new("\t＝HYPERLINK(\"https://example.invalid\")"),["gallery"]=new(null,Values:["https://example.invalid/a?X=1","https://example.invalid/b"],Provenance:"Synthetic only"),
                ["boolean"]=new("true",ExportCellType.Boolean) });await Task.Yield();}
        }
        var profile=ExportProfiles.Default(source) with {Provenance=true};
        string path=Path.Combine(root,"test.xlsx");var result=await ExportWriter.WriteAsync(source,profile,path);
        var imported=XlsxInput.Read(path,XlsxInput.Sheets(path).First(),true);
        That(imported.Rows.Length==130 && imported.Rows[0][0]=="000042" && imported.Rows[0][7]!.EndsWith("_x0000_",StringComparison.Ordinal) &&
            imported.Warnings.Any(w=>w.Contains("číselná",StringComparison.Ordinal)),"safe XLSX import preserves text and warns on numeric identity risk");
        using(var zip=ZipFile.OpenRead(path))
        {
            XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            using var stream=zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();var sheet=XDocument.Load(stream);
            That(sheet.Root!.Name==ns+"worksheet" && sheet.Descendants(ns+"row").Count()==131,"XLSX namespaces and every streamed row");
            var row=sheet.Descendants(ns+"row").Skip(1).First();var cells=row.Elements(ns+"c").ToArray();
            That((string?)cells[0].Attribute("t")=="inlineStr" && cells[0].Value=="000042" && cells[1].Value.Length==30 && cells[2].Value=="00112233",
                "identifier types and zeros preserved without formula cells");
            That((string?)cells[3].Attribute("t")=="n" && cells[3].Value=="-12.5" && (string?)cells[4].Attribute("t")=="inlineStr" &&
                cells[4].Value=="1234567890123456.7" && cells[5].Value=="0" && !cells[6].HasElements,
                "real numbers, precision fallback, zero and genuinely blank cell");
            That(!sheet.Descendants(ns+"f").Any() && cells[8].Value.Contains("HYPERLINK",StringComparison.Ordinal) &&
                cells[7].Value.Contains("_x005F_x0000_",StringComparison.Ordinal),"literal formula-like and escaped SpreadsheetML text");
            That((string?)cells[10].Attribute("t")=="b" && cells[10].Value=="1","semantic boolean is a real XLSX boolean cell");
            That(zip.GetEntry("xl/worksheets/sheet2.xml")!=null && result.Diagnostics>0,"provenance and mandatory diagnostics");
        }
        That(ExportProfiles.FromJson(ExportProfiles.ToJson(profile))==profile ||
            ExportProfiles.FromJson(ExportProfiles.ToJson(profile)).Fields.SequenceEqual(profile.Fields),"versioned profile roundtrip");
        try{ExportProfiles.FromJson(ExportProfiles.ToJson(profile).Replace("\"Version\": 1","\"Version\": 90",StringComparison.Ordinal));throw new Exception("Expected invalid version");}
        catch(InvalidDataException) { }
        foreach(char separator in new[]{';',',','\t'})
        {
            string csv=Path.Combine(root,"csv-"+(int)separator+".csv");
            await ExportWriter.WriteAsync(source,profile with {Format=ExportFormat.Csv,Information=false,Delimiter=separator},csv);
            byte[] bytes=await File.ReadAllBytesAsync(csv);string text=Encoding.UTF8.GetString(bytes.AsSpan(3));
            That(bytes.AsSpan(0,3).SequenceEqual(new byte[]{239,187,191}) && text.Contains("-12,5",StringComparison.Ordinal) &&
                text.Contains("'\t＝HYPERLINK",StringComparison.Ordinal),"CSV encoding, comma decimal and Unicode formula protection");
            var parsed=TabularInput.Read(text,separator,true);That(parsed.Rows.Length==130 && parsed.Rows[0][7]!.Contains("řádek \"dva\"",StringComparison.Ordinal),
                "CSV escaped quotes, delimiter and multiline values roundtrip");
        }
        byte[] original=await File.ReadAllBytesAsync(path);
        try{await ExportWriter.WriteAsync(source,profile,path);throw new Exception("Expected collision");}catch(IOException e) when(e.Message=="ExportCollision") { }
        using(var canceled=new CancellationTokenSource())
        {
            async IAsyncEnumerable<ExportRecord> Cancel([EnumeratorCancellation]CancellationToken ct)
            {await foreach(var row in Read(ct)){yield return row;canceled.Cancel();}}
            try{await ExportWriter.WriteAsync(source with {Read=Cancel},profile,path,ExportCollision.Overwrite,cancellation:canceled.Token);throw new Exception("Expected cancel");}
            catch(OperationCanceledException) { }
        }
        var afterCancel=await File.ReadAllBytesAsync(path);
        That(original.AsSpan().SequenceEqual(afterCancel) && !Directory.EnumerateFiles(root,".radimhub-*").Any(),
            "cancel preserves original and removes only owned temporary files");
        var longSource=source with {Read=Long,Count=1};
        async IAsyncEnumerable<ExportRecord> Long([EnumeratorCancellation]CancellationToken ct)
        {ct.ThrowIfCancellationRequested();yield return new("long",new Dictionary<string,ExportValue>{["text"]=new(new string('ž',40_000))});await Task.Yield();}
        string longPath=Path.Combine(root,"long.xlsx");
        try{await ExportWriter.WriteAsync(longSource,profile,longPath);throw new Exception("Expected long limit");}
        catch(InvalidDataException e) when(e.Message=="XlsxCellLimitChooseLinkedSheetOrCsv") { }
        That(!File.Exists(longPath),"oversized value never silently truncates or creates a completed file");
        await ExportWriter.WriteAsync(longSource,profile with {LongText=ExportLongText.LinkedSheet},longPath);
        using(var zip=ZipFile.OpenRead(longPath))That(zip.GetEntry("xl/worksheets/sheet2.xml")!=null,"explicit linked overflow sheet");
        var unique=await ExportWriter.WriteAsync(source,profile,path,ExportCollision.Unique);That(unique.Path!=path,"unique collision naming");
        string evidence=Path.GetFullPath("artifacts/g4-g5");Directory.CreateDirectory(evidence);
        File.Copy(path,Path.Combine(evidence,"synthetic-types.xlsx"),true);
        Console.WriteLine("PASS G5 actual XLSX and CSV: types, precision, Unicode, multiline, injection, all rows, long values, profiles, collision, cancellation and atomic publication");
    }
}
