using System.Security.Cryptography;
using System.Text;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Mastermind;
using RadimHub.Restore;
using RadimHub.Shell;

internal static partial class BackupLab
{
    internal static void MastermindAttachmentsRoundTrip(string root)
    {
        Directory.CreateDirectory(root);
        var source = new LiveRoot(Path.Combine(root, "src-profile"));
        var destination = new LiveRoot(Path.Combine(root, "dst-profile"));
        var sourceStore = new ManagedMaps(source.Paths.ModuleDirectory(MastermindModule.Id));
        var destinationStore = new ManagedMaps(destination.Paths.ModuleDirectory(MastermindModule.Id));
        string[] selection = [MastermindModule.Id];

        // Build 3 realistic attachment fixtures: small Czech UTF-8 text, PDF fixture, 1 MiB binary
        byte[] txtBytes = Encoding.UTF8.GetBytes("Poznámka k projektu – žluťoučký kůň úpěl ďábelské ódy.\n");
        byte[] pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
        byte[] binBytes = new byte[1024 * 1024];
        new Random(20261219).NextBytes(binBytes);

        string txtSha = Convert.ToHexString(SHA256.HashData(txtBytes)).ToLowerInvariant();
        string pdfSha = Convert.ToHexString(SHA256.HashData(pdfBytes)).ToLowerInvariant();
        string binSha = Convert.ToHexString(SHA256.HashData(binBytes)).ToLowerInvariant();

        string externalLinkFile = Path.Combine(root, "externi-soubor.txt");
        File.WriteAllText(externalLinkFile, "Externí odkaz mimo zálohu");

        string archive;
        Guid nodeWithAttsId;
        using (var sourceShell = new LiveShell(source))
        {
            var v2 = sourceShell.V2;
            var map = Map.New();
            map = map.Add(map.RootId, default, out nodeWithAttsId);
            var attTxt = AttachmentRules.FromBytes("poznamky-projektu.txt", txtBytes);
            var attPdf = AttachmentRules.FromBytes("specifikace.pdf", pdfBytes);
            var attBin = AttachmentRules.FromBytes("data-1mib.bin", binBytes);
            map = map.Change([nodeWithAttsId], n => n with
            {
                Text = "Uzel s přenosnými přílohami",
                Link = externalLinkFile,
                Attachments = [attTxt, attPdf, attBin]
            });

            sourceStore.EnsureStore();
            string managedMapPath = Path.Combine(sourceStore.Folder, "Prilohy.mmind");
            MapFile.Write(managedMapPath, map, null, staging: sourceStore.Parent);
            Require(new FileInfo(managedMapPath).Length < 10_000_000, "Správovaná mapa s přílohami musí být pod 10 MB");
            sourceStore.WriteLibrary(sourceStore.ReadLibrary().Remember("Prilohy.mmind"));

            var review = v2.InspectSelection(selection);
            archive = review.File;
            var published = Pumped(() => v2.Publish(review, true, null));
            Require(published.State == V2PublicationState.Verified && File.Exists(archive), "Publikace zálohy s přílohami");

            // Confirm external link file is NOT included in backup archive
            using var zip = System.IO.Compression.ZipFile.OpenRead(archive);
            using var input = zip.GetEntry("manifest.json")!.Open();
            using var manifest = System.Text.Json.JsonDocument.Parse(input);
            var fileIds = manifest.RootElement.GetProperty("components").EnumerateArray()
                .Single(c => c.GetProperty("id").GetString() == MastermindModule.Id)
                .GetProperty("files").EnumerateArray()
                .Select(e => e.GetProperty("id").GetString()).ToArray();
            Require(fileIds.ToHashSet().SetEquals(["library", "m-Prilohy"]), "Záloha smí obsahovat jen knihovnu a spravovanou mapu");
        }

        // Delete external file before restoring into a clean second profile
        File.Delete(externalLinkFile);

        using (var targetShell = new LiveShell(destination))
        {
            var v2 = targetShell.V2;
            var imported = Pumped(() => v2.ImportAsync(archive, CancellationToken.None));
            Require(imported is { State: V2PublicationState.Verified, Receipt.FileName: not null }, "Import zálohy do čistého profilu");
            var archived = Path.Combine(v2.Archives, imported.Receipt!.FileName!);
            var inspection = Pumped(() => v2.Verify(archived, CancellationToken.None));
            Require(inspection.Components.Any(c => c.Id == MastermindModule.Id), "Ověřený archiv musí obsahovat Mastermind");
            var plan = Pumped(() => v2.Preview(archived, selection, RestoreMode.Replace, false, []));
            try
            {
                var result = Ui(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
                Require(result.Transaction.Outcome == RestoreOutcome.Committed, "Obnova Mastermindu s přílohami musí být Committed");
            }
            finally { Pumped(async () => { await plan.DisposeAsync(); return true; }); }
        }

        // Verify restored map in clean profile: extract every attachment and compare SHA-256
        string restoredMapPath = Path.Combine(destinationStore.Folder, "Prilohy.mmind");
        Require(File.Exists(restoredMapPath), "Obnovená mapa chybí");
        var restored = MapFile.Read(restoredMapPath, out _);
        var restoredNode = restored.Map.Nodes.Single(n => n.Id == nodeWithAttsId);
        Require(restoredNode.Attachments.Length == 3, "Obnovený uzel musí mít všechny 3 přílohy");
        Require(restoredNode.Link == externalLinkFile, "Externí odkaz musí zůstat zachován jako odkaz");

        string exportDir = Path.Combine(root, "restored-extract");
        Directory.CreateDirectory(exportDir);
        foreach (var att in restoredNode.Attachments)
        {
            string outPath = Path.Combine(exportDir, att.Name);
            AttachmentRules.ExportToFile(att, outPath, overwrite: false);
            string actualSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(outPath))).ToLowerInvariant();
            string expectedSha = att.Name switch
            {
                "poznamky-projektu.txt" => txtSha,
                "specifikace.pdf" => pdfSha,
                "data-1mib.bin" => binSha,
                _ => throw new InvalidOperationException("Neočekávaná příloha: " + att.Name)
            };
            Require(actualSha == expectedSha, $"SHA-256 nesoulad po Backup V2 obnově u {att.Name}");
        }
    }
}
