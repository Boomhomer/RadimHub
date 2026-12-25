using RadimHub.Backup;
using RadimHub.Mastermind;
using RadimHub.Restore;
using SkiaSharp;

internal static partial class BackupLab
{
    internal static void MastermindGsRoundTrip(string root)
    {
        Directory.CreateDirectory(root);
        var source = new LiveRoot(Path.Combine(root, "src-gs"));
        var destination = new LiveRoot(Path.Combine(root, "dst-gs"));
        var sourceStore = new ManagedMaps(source.Paths.ModuleDirectory(MastermindModule.Id));
        var destinationStore = new ManagedMaps(destination.Paths.ModuleDirectory(MastermindModule.Id));
        string[] selection = [MastermindModule.Id];

        byte[] png;
        using (var surface = SKSurface.Create(new SKImageInfo(24, 24, SKColorType.Bgra8888, SKAlphaType.Premul)))
        {
            surface.Canvas.Clear(SKColors.DarkOrange);
            using var img = surface.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            png = data.ToArray();
        }
        var icon = IconLibrary.LoadAndValidatePng(png, "BackupIkona");
        string tplId = Guid.NewGuid().ToString("N");
        string tplFile;
        string archive;

        using (var sourceShell = new LiveShell(source))
        {
            var v2 = sourceShell.V2;
            sourceStore.EnsureStore();
            sourceStore.WriteCustomIcon(icon);
            var tpl = MapTemplates.CreateTemplateFromMap(MapTemplates.Plan(), new TemplateExportOptions([]));
            tplFile = sourceStore.WriteCustomTemplate(tpl, tplId);

            var map = Map.New();
            map = map.Add(map.RootId, default, out var c1).Change([c1], n => n with
            {
                Text = "Zálohovaný uzel s ikonou",
                GraphicIcon = NodeIcon.FromCustom(icon)
            });
            string mapPath = Path.Combine(sourceStore.Folder, "ProjektGS.mmind");
            MapFile.Write(mapPath, map, null, staging: sourceStore.Parent);

            var lib = Library.Empty with
            {
                Maps = [new LibraryEntry("ProjektGS.mmind", "Práce", true, DateTimeOffset.UtcNow)],
                Themes = [new NamedTheme("Můj motiv", MapTheme.Sand)],
                FavoriteIcons = ["builtin:status-check", "custom:" + icon.Sha256],
                CustomIcons = [new LibraryIconEntry(icon.Sha256, icon.Name, icon.Width, icon.Height)],
                Palettes = [new BranchPalette("Moje paleta", [0x123456, 0x654321])],
                Presets = [new StylePreset("Můj preset", PresetTarget.Node, new StyleOverride { Fill = 0xeeeeee })],
                Templates = [new LibraryTemplateEntry(tplId, "Moje šablona", "Plánování", tplFile, DateTimeOffset.UtcNow)]
            };
            sourceStore.WriteLibrary(lib);

            var review = v2.InspectSelection(selection);
            archive = review.File;
            var published = Pumped(() => v2.Publish(review, true, null));
            Require(published.State == V2PublicationState.Verified && File.Exists(archive), "Publikace zálohy MM-GS musí být Verified");
        }

        using (var targetShell = new LiveShell(destination))
        {
            var v2 = targetShell.V2;
            var imported = Pumped(() => v2.ImportAsync(archive, CancellationToken.None));
            Require(imported is { State: V2PublicationState.Verified, Receipt.FileName: not null }, "Import zálohy MM-GS");
            var archived = Path.Combine(v2.Archives, imported.Receipt!.FileName!);
            var inspection = Pumped(() => v2.Verify(archived, CancellationToken.None));
            Require(inspection.Components.Any(c => c.Id == MastermindModule.Id), "Archiv musí obsahovat Mastermind");
            var plan = Pumped(() => v2.Preview(archived, selection, RestoreMode.Replace, false, []));
            try
            {
                var result = Ui(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
                Require(result.Transaction.Outcome == RestoreOutcome.Committed, "Obnova MM-GS musí být Committed");
            }
            finally { Pumped(async () => { await plan.DisposeAsync(); return true; }); }
        }

        var restoredLib = destinationStore.ReadLibrary();
        Require(restoredLib.CustomIcons.Length == 1 && restoredLib.CustomIcons[0].Sha256 == icon.Sha256, "Obnovená knihovna musí obsahovat vlastní ikonu");
        Require(restoredLib.Templates.Length == 1 && restoredLib.Templates[0].FileName == tplFile, "Obnovená knihovna musí obsahovat vlastní šablonu");
        Require(restoredLib.FavoriteIcons.Contains("builtin:status-check"), "Obnovená knihovna musí obsahovat oblíbené ikony");
        Require(restoredLib.Palettes.Length == 1 && restoredLib.Presets.Length == 1, "Obnovená knihovna musí obsahovat palety a presety");
        Require(destinationStore.ReadCustomIconBytes(icon.Sha256)!.SequenceEqual(png), "Obnovené bajty PNG ikony nesouhlasí");
        var restoredTpl = destinationStore.ReadCustomTemplate(tplFile);
        Require(restoredTpl.Nodes.Length >= 4, "Obnovená vlastní šablona musí být čitelná");
    }
}
