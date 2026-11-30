using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using RadimHub.XmlFeeds;
using static Checks;

internal static partial class ExportChecks
{
    internal static async Task Hardening(string root,WorkerClient worker)
    {
        ExportColumn[] columns=[new("ean","EAN"),new("gallery","Galerie"),new("net","Číslo",ExportCellType.Number),
            new("precise","Přesná hodnota",ExportCellType.Number),new("flag","Příznak",ExportCellType.Boolean),new("text","Popis")];
        var source=ExportSources.Snapshot("hardening","Syntetická projekce",columns,
        [
            new("r1",new Dictionary<string,ExportValue>
            {
                ["ean"]=new("000042"),
                ["gallery"]=new("unused",Values:["interpreted"],Original:["origin 1","origin 2"],Diagnostic:"Interpreted",OriginalDiagnostic:"Original",
                    Provenance:"{\"feed\":\"f1\",\"generation\":\"g1\"}"),
                ["net"]=new("-12.5"),
                ["precise"]=new("1234567890123456"),
                ["flag"]=new("TRUE"),
                ["text"]=new("\t＝SUM(1)"),
            },"Conditional")
        ]);
        var fields=ExportProfiles.Default(source).Fields;
        fields[1]=fields[1] with {Header="Odkaz",Raw=true,Multiple=ExportMultiple.Columns,Occurrences=3};
        var csvProfile=ExportProfiles.Default(source) with {Fields=fields,Format=ExportFormat.Csv,Information=false,Provenance=true};
        string csv=Path.Combine(root,"projection.csv");
        var preview=await ExportWriter.PreviewAsync(source,csvProfile);
        That(preview.Headers.SequenceEqual(["EAN","Odkaz 1","Odkaz 2","Odkaz 3","Číslo","Přesná hodnota","Příznak","Popis","Provenance (JSON)","Diagnostika / úplnost"]),
            "projection expands headers and appends requested CSV evidence");
        var row=preview.Rows.Single();
        That(row[0].Text=="000042" && row[1].Text=="origin 1" && row[2].Text=="origin 2" && row[3].Text==null &&
            row[4] is {Text:"-12,5",Type:ExportCellType.Number} && row[5] is {Text:"1234567890123456",Type:ExportCellType.Text} &&
            row[6] is {Text:"true",Type:ExportCellType.Boolean} && row[7].Text!.StartsWith("'\t＝",StringComparison.Ordinal),
            "shared projection preserves original text, typed numbers, precision, boolean and safe CSV");
        That(row[^1].Text!.Contains("Odkaz: Original",StringComparison.Ordinal) && !row[^1].Text!.Contains("Interpreted",StringComparison.Ordinal),
            "diagnostics follow selected representation");
        await ExportWriter.WriteAsync(source,csvProfile,csv);
        var table=TabularInput.Read(await File.ReadAllTextAsync(csv),';',true);
        That(preview.Headers.SequenceEqual(table.Headers) && table.Rows.Single().SequenceEqual(row.Select(c=>c.Text)),
            "CSV headers, cells, evidence and diagnostics equal the preview");
        var proof=JsonSerializer.Deserialize<Dictionary<string,string>>(table.Rows[0][^2]!)!;
        That(proof["gallery"].Contains("g1",StringComparison.Ordinal) && !Directory.EnumerateFiles(root,"*.proof").Any(),
            "CSV publishes provenance with the row in the same file");
        var original=await File.ReadAllBytesAsync(csv);
        foreach(var invalid in new[]{csvProfile with {Information=true},csvProfile with {LongText=ExportLongText.LinkedSheet},
            csvProfile with {Fields=[fields[1] with {Multiple=ExportMultiple.Sheet}]}})
        {
            var imported=ExportProfiles.FromJson(ExportProfiles.ToJson(invalid),forEditing:true);
            That(imported.Format==invalid.Format && imported.Information==invalid.Information && imported.LongText==invalid.LongText &&
                imported.Fields.SequenceEqual(invalid.Fields),"stored legacy settings remain editable without silent conversion");
            int reads=0;
            var observed=source with {Read=token=>{reads++;return source.Read(token);}};
            try {await ExportWriter.WriteAsync(observed,imported,csv,ExportCollision.Overwrite);throw new Exception("Expected unsupported profile");}
            catch(InvalidDataException e) when(e.Message.Contains("XLSX",StringComparison.Ordinal)) { }
            byte[] preserved=await File.ReadAllBytesAsync(csv);
            That(reads==0 && original.SequenceEqual(preserved) &&
                !Directory.EnumerateFiles(root,".radimhub-*").Any(),"unsupported profile rejected before opening the source or output");
        }

        var xlsx=Path.Combine(root,"projection.xlsx");
        var large=source with {Read=WithLongText};
        async IAsyncEnumerable<ExportRecord> WithLongText([System.Runtime.CompilerServices.EnumeratorCancellation]CancellationToken ct)
        {
            await foreach(var item in source.Read(ct))
            {
                var values=new Dictionary<string,ExportValue>(item.Values){["text"]=new(new string('ž',40_000))};
                yield return item with {Values=values};
            }
        }
        var xlsxProfile=csvProfile with {Format=ExportFormat.Xlsx,LongText=ExportLongText.LinkedSheet,
            Fields=[fields[0],fields[1] with {Raw=false,Multiple=ExportMultiple.Sheet,Separator=" + "},..fields.Skip(2)]};
        var xlsxPreview=await ExportWriter.PreviewAsync(large,xlsxProfile);
        That(xlsxPreview.Rows[0][1].Text!.Contains("Výskyty: 1",StringComparison.Ordinal) &&
            xlsxPreview.Rows[0][5].Text!.Contains("list Výskyty",StringComparison.Ordinal) &&
            xlsxPreview.Rows[0][^1].Text!.Contains("LinkedLongValue",StringComparison.Ordinal),"preview shows linked sheets and long-cell diagnostics");
        await ExportWriter.WriteAsync(large,xlsxProfile,xlsx);
        var reimport=XlsxInput.Read(xlsx,"Výsledky",true);
        That(reimport.Headers.SequenceEqual(xlsxPreview.Headers) && reimport.Rows[0].SequenceEqual(xlsxPreview.Rows[0].Select(c=>c.Text)),
            "actual workbook matches shared projected values and headers");
        using(var zip=ZipFile.OpenRead(xlsx))
        {
            using var stream=zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
            XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var cells=XDocument.Load(stream).Descendants(ns+"row").Last().Elements(ns+"c").ToArray();
            That((string?)cells[2].Attribute("t")=="n" && (string?)cells[3].Attribute("t")=="inlineStr" &&
                (string?)cells[4].Attribute("t")=="b" && zip.GetEntry("xl/worksheets/sheet3.xml")!=null,
                "XLSX physical types and separate provenance sheet");
        }
        await HistoryChecks.VerifyExportEvidence(root,worker);
        Console.WriteLine("PASS G5.1 CSV and XLSX provenance, profile validation, common projection and historical export diagnostics");
    }
}
