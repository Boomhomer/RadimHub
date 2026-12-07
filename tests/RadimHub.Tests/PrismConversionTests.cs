using System.Collections.Immutable;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;

/// <summary>
/// IC-B B2: the shared conversion orchestration runs a batch programmatically, without the Prism screen. A saved profile
/// supplies the settings; the collision mode decides, never the profile alone.
/// </summary>
internal static class PrismConversionTests
{
    private static readonly List<object> Evidence = [];
    private static void Check(bool value, string message = "Assertion failed") { if (!value) throw new InvalidOperationException(message); }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    internal static void Register(Action<string, Action> run)
    {
        run("IC-B B2 unattended conversion from a profile without the Prism screen numbers collisions", Unattended);
        run("IC-B B2 unattended replacement only with explicit authorization", Authorized);
        run("IC-B B2 interactive conversion needs a resolver and asks before replacing", Interactive);
        run("IC-B B2 retry of failed items keeps settings, protection and mode", Retry);
        Directory.CreateDirectory("TestResults/prism-conversion");
        File.WriteAllText("TestResults/prism-conversion/evidence.json", JsonSerializer.Serialize(Evidence, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Root = Directory.CreateTempSubdirectory("RadimHub-B2-").FullName;
        internal readonly TaskService Tasks = new();
        internal readonly CancellationTokenSource Lifetime = new();
        internal readonly ImageBatchTaskService Batches;
        internal readonly ImageConverterServices Services;
        internal readonly PrismConversionService Conversions;
        internal Fixture()
        {
            Batches = new(Tasks, Lifetime.Token);
            Services = new(Path.Combine(Root, "data"));
            Conversions = new(Batches, Services);
        }
        internal string Image(string name, Color color)
        {
            string path = Path.GetFullPath(Path.Combine(Root, name)); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var bitmap = new Bitmap(40, 30); using (var g = Graphics.FromImage(bitmap)) g.Clear(color);
            bitmap.Save(path, ImageFormat.Png); return path;
        }
        /// <summary>A saved profile with the factory values of Prism, as a user would keep it ("ask before replacing").</summary>
        internal ImageBatchSettings ProfileSettings()
        {
            var profile = Services.Profiles!.Create("B2 test", ConverterRules.Factory);
            var settings = Conversions.SettingsFromProfile(profile.Id);
            Check(settings.CollisionPolicy == BatchCollisionPolicy.Overwrite && settings.OutputMode == BatchOutputMode.ConvertedBesideSource);
            return settings;
        }
        internal ImageBatchResult Run(PrismConversionRequest request, IBatchConflictResolver? resolver = null)
        {
            var session = Conversions.Start(request, resolver);
            var result = session.Completion.WaitAsync(TimeSpan.FromSeconds(120)).GetAwaiter().GetResult();
            Check(SpinWait.SpinUntil(() => Batches.IsQuiescent, 10_000), "Batch did not finish its work");
            return result;
        }
        public void Dispose()
        {
            Batches.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            Batches.Dispose(); Tasks.Dispose(); Lifetime.Dispose();
            Directory.Delete(Root, true);
        }
    }

    private static string Target(ImageBatchSettings settings, string source) => Path.Combine(Path.GetDirectoryName(source)!, settings.SubfolderName,
        Path.GetFileNameWithoutExtension(source) + ImageFormats.Extension(settings.Conversion.Format));

    private static void Unattended()
    {
        using var f = new Fixture(); int forms = Application.OpenForms.Count;
        string source = f.Image("in/photo.png", Color.SteelBlue);
        var settings = f.ProfileSettings();
        string target = Target(settings, source); Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.WriteAllText(target, "keep");
        var request = new PrismConversionRequest([new(source)], settings);
        Check(PrismConversionService.EffectivePolicy(request) == BatchCollisionPolicy.Number, "A profile authorized an unattended replacement");
        var result = f.Run(request);
        var item = result.Items.Single();
        Check(item.State == BatchItemState.Completed && item.Image!.OutputPath!.EndsWith(" (1)" + Path.GetExtension(target), StringComparison.OrdinalIgnoreCase) &&
            File.ReadAllText(target) == "keep", JsonSerializer.Serialize(result));
        Check(Application.OpenForms.Count == forms, "A window was opened");
        Check(f.Tasks.Snapshot.Count(t => t.ModuleId == "ImageConverter" && t.Name == "Dávková konverze obrázků") == 1);
        var skip = f.Run(request with { Settings = settings with { CollisionPolicy = BatchCollisionPolicy.Skip } });
        Check(skip.Items.Single().State == BatchItemState.Skipped && File.ReadAllText(target) == "keep");
        Evidence.Add(new { test = "icb-b2-unattended", output = item.Image!.OutputPath, skipped = skip.Items.Single().State.ToString() });
    }

    private static void Authorized()
    {
        using var f = new Fixture(); string source = f.Image("in/photo.png", Color.OrangeRed);
        var settings = f.ProfileSettings();
        string target = Target(settings, source); Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.WriteAllText(target, "old");
        var request = new PrismConversionRequest([new(source)], settings) { AuthorizeOverwrite = true };
        Check(PrismConversionService.EffectivePolicy(request) == BatchCollisionPolicy.Overwrite);
        var item = f.Run(request).Items.Single();
        Check(item.State == BatchItemState.Completed && string.Equals(item.Image!.OutputPath, target, StringComparison.OrdinalIgnoreCase) &&
            new FileInfo(target).Length > 3, "Authorized replacement did not happen");
        // Authorization never applies to an original.
        string inPlace = f.Image("same/a.png", Color.Green); string before = Hash(inPlace);
        var own = f.Run(new PrismConversionRequest([new(inPlace)], settings with { OutputMode = BatchOutputMode.BesideSource,
            Conversion = settings.Conversion with { Format = ImageFileFormat.Png } }) { AuthorizeOverwrite = true });
        Check(own.Items.Single().Error?.Code == ImageErrorCode.SourceDestinationConflict && Hash(inPlace) == before);
    }

    private sealed class Resolver(BatchConflictChoice choice) : IBatchConflictResolver
    {
        internal int Calls;
        public Task<IReadOnlyList<BatchConflictChoice>> ResolveAsync(IReadOnlyList<BatchConflict> conflicts, CancellationToken token)
        { Interlocked.Increment(ref Calls); return Task.FromResult<IReadOnlyList<BatchConflictChoice>>(conflicts.Select(_ => choice).ToArray()); }
    }

    private static void Interactive()
    {
        using var f = new Fixture(); string source = f.Image("in/photo.png", Color.Purple);
        var settings = f.ProfileSettings();
        string target = Target(settings, source); Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.WriteAllText(target, "old");
        var request = new PrismConversionRequest([new(source)], settings) { Interaction = PrismConversionInteraction.Interactive };
        try { f.Conversions.Start(request); throw new Exception("Interactive start without a resolver"); } catch (ArgumentException) { }
        Check(PrismConversionService.EffectivePolicy(request) == BatchCollisionPolicy.Ask);
        var skip = new Resolver(BatchConflictChoice.Skip);
        Check(f.Run(request, skip).Items.Single().State == BatchItemState.Skipped && skip.Calls == 1 && File.ReadAllText(target) == "old");
        var replace = new Resolver(BatchConflictChoice.Overwrite);
        Check(f.Run(request, replace).Items.Single().State == BatchItemState.Completed && replace.Calls == 1 && File.ReadAllText(target) != "old");
    }

    private static void Retry()
    {
        using var f = new Fixture();
        string good = f.Image("in/good.png", Color.Teal), bad = f.Image("in/bad.png", Color.Gold);
        var settings = f.ProfileSettings() with { ValidateBeforeProcessing = false };
        File.WriteAllText(bad, "not an image");
        var request = new PrismConversionRequest([new(good), new(bad)], settings);
        var session = f.Conversions.Start(request);
        var result = session.Completion.WaitAsync(TimeSpan.FromSeconds(120)).GetAwaiter().GetResult();
        Check(SpinWait.SpinUntil(() => f.Batches.IsQuiescent, 10_000));
        Check(result.Items.Count(i => i.SourcePath == bad && i.State == BatchItemState.Failed) == 1, JsonSerializer.Serialize(result));
        f.Image("in/bad.png", Color.Gold);
        var retry = PrismConversionService.RetryRequest(session, result);
        Check(retry.Inputs.Single().Path == bad && retry.ProtectedSources.Contains(good, StringComparer.OrdinalIgnoreCase) &&
            retry.Interaction == request.Interaction && retry.Settings == request.Settings);
        var again = f.Run(retry);
        Check(again.Items.Single().State == BatchItemState.Completed && again.Items.Single().SourcePath == bad);
        try { PrismConversionService.RetryRequest(session, again); throw new Exception("Nothing to retry was accepted"); } catch (InvalidOperationException) { }
    }
}
