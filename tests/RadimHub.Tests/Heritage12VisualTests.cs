using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Contracts;

internal static partial class ArchivistTests
{
    /// <summary>
    /// RV-05 and RV-07A at 100, 125, 150 and 200 % DPI, light and dark: the place page and the record profile of a short
    /// record without a back side and of a long record. The profile has one vertical scroll and its last part is reachable.
    /// Screenshots go to --screenshots for the visual check.
    /// </summary>
    private static void Heritage12Visual()
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            using var dpi = new SystemDpi(scale);
            using var env = new Env();
            using var session = new Session(env, size: new((int)(1280 * scale), (int)(860 * scale)));
            string media = Path.Combine(env.Root, "media");
            session.Import(HeritageFixture(media, 30), "Sbírka");
            var view = session.View;
            view.Store.SetMediaFolder("Sbírka", media);
            Press(view, "ArchivistDismiss");
            view.Store.Commit(view.Catalog!, c =>
            {
                var shortOne = c.Items.Single(i => i.Id == "P000002").Raw;
                shortOne.Remove("imageBackRelativePath");
                shortOne["notes"] = "";
                var longOne = c.Items.Single(i => i.Id == "P000003").Raw;
                longOne["title"] = "Velmi dlouhý vlastní název pohlednice, který se do jednoho řádku hlavičky nevejde ani na širokém okně";
                longOne["notes"] = string.Join("\n", Enumerable.Range(1, 40).Select(n => $"Řádek poznámky {n}: dlouhý text, který musí zůstat dosažitelný jediným posuvníkem."));
                c.AddPlace("Frýdlant", "Friedland", ["Frýdlant v Čechách"], DateTimeOffset.UtcNow, "CZ");
                c.AddPlace("Frýdlant", "Friedland", ["Friedland (Mecklenburg)"], DateTimeOffset.UtcNow, "DE");
            }, default);
            session.Await(view.Reload());
            int percent = (int)(scale * 100);
            foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
            {
                session.Shell.SetTheme(theme);
                string tag = $"{percent}-{(theme == HubTheme.Light ? "light" : "dark")}";
                view.Navigate(ArchivistWorkspace.Place.Places);
                session.Settle();
                Capture(session.Shell, $"her12-mista-{tag}");

                foreach (string id in new[] { "P000002", "P000003" })
                {
                    view.Navigate(ArchivistWorkspace.Place.Catalog);
                    session.Settle();
                    view.Pick(id);
                    Key(view.Gallery, Keys.Enter);
                    session.Settle();
                    var profile = Find<RecordProfile>(view, "RecordProfile");
                    Pump(() => profile.PictureCount >= 1);
                    session.Settle();
                    string kind = id == "P000002" ? "kratky" : "dlouhy";
                    Capture(session.Shell, $"her12-detail-{kind}-{tag}");
                    var scrolls = Descendants(profile).OfType<ScrollableControl>().Where(s => s.Visible && s.VerticalScroll.Visible).ToArray();
                    var boxes = Descendants(profile).OfType<TextBoxBase>().Where(b => b.Visible && b is RichTextBox { ScrollBars: not RichTextBoxScrollBars.None } or TextBox { ScrollBars: not ScrollBars.None }).ToArray();
                    Check(scrolls.Length == 0 && boxes.Length == 0, $"RV-05 {tag} {id}: a second vertical scroll ({scrolls.Length + boxes.Length})");
                    if (id == "P000002") Check(!Find<PictureBox>(profile, "ProfileSide1").Visible, $"RV-05 {tag}: a missing back takes no place");
                    var heading = Find<Label>(profile, "ProfileHeading");
                    Check(TextRenderer.MeasureText(heading.Text, heading.Font, new(heading.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height <= heading.Height + 1,
                        $"RV-05 {tag} {id}: the heading is cut off");
                    profile.AutoScrollPosition = new Point(0, int.MaxValue / 4);
                    session.Settle();
                    var last = profile.Controls.Cast<Control>().Where(c => c.Visible).MaxBy(c => c.Bottom)!;
                    Check(last.Bottom <= profile.ClientSize.Height + 2, $"RV-05 {tag} {id}: the end is not reachable ({last.Name} {last.Bottom} > {profile.ClientSize.Height})");
                    Check(id == "P000002" || profile.VerticalScroll.Visible, $"RV-05 {tag}: the long record scrolls in the profile");
                    if (id == "P000003") Capture(session.Shell, $"her12-detail-dlouhy-konec-{tag}");
                    Press(view, "ArchivistBack");
                    session.Settle();
                }
            }
        }

        static IEnumerable<Control> Descendants(Control c) => c.Controls.Cast<Control>().SelectMany(x => Descendants(x).Prepend(x));
    }
}
