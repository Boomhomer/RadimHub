namespace RadimHub.Modules.Memoir.Data;

/// <summary>Built-in template descriptor (8 factory templates for Memoir 0.5.0).</summary>
public sealed record BuiltInMemoirTemplate(string Id, string Name, string Description, Func<MemoirTemplate> Build);

/// <summary>Factory templates and custom template instantiation/capture for Memoir 0.5.0 (MEM-KM-02).</summary>
public static class MemoirTemplates
{
    public static readonly BuiltInMemoirTemplate[] BuiltIn =
    [
        new("project", "Projektové poznámky", "Cíl projektu, přehled milníků, checklist úkolů a klíčová rozhodnutí.", ProjectNotes),
        new("meeting", "Schůzka", "Agenda, klíčové body diskuse, rámeček rozhodnutí a další kroky.", MeetingNotes),
        new("guide", "Návod", "Strukturovaný postup krok za krokem s upozorněním a kontrolním seznamem.", HowToGuide),
        new("study", "Studijní poznámka", "Hlavní pojmy v tabulce, shrnutí látky a otázky k zopakování.", StudyNote),
        new("research", "Výzkum", "Výzkumná otázka, srovnávací tabulka poznatků a průběžný závěr.", ResearchNote),
        new("checklist", "Checklist", "Čistý kontrolní seznam úkolů připravený k okamžitému odškrtávání.", ChecklistTemplate),
        new("brainstorm", "Brainstorm", "Volná nástěnka s barevnými lístky nápadů kolem hlavního tématu.", BrainstormBoard),
        new("daily", "Denní zápis", "Priority dne, pracovní poznámky a stručná večerní reflexe.", DailyJournal)
    ];

    public static MemoirPage CreatePageFromTemplate(
        MemoirDocument doc,
        MemoirNotebook notebook,
        MemoirTemplate template,
        string? pageTitle,
        MemoirPage? parentTopic,
        out string[] warnings)
    {
        var warnList = new List<string>();
        string title = string.IsNullOrWhiteSpace(pageTitle)
            ? MemoirKnowledge.UniquePageTitle(notebook, template.Name)
            : pageTitle.Trim();
        if (title.Length > MemoirDocument.MaxName) title = title[..MemoirDocument.MaxName];

        var copiedNotes = new List<MemoirNote>(template.Notes.Count);
        foreach (MemoirNote src in template.Notes)
        {
            MemoirNote copy = src.Copy();
            // Validate internal references so a template never creates silent broken references
            if (copy.Kind == NoteKind.Link && MemoirTarget.IsInternal(copy.Target))
            {
                ResolvedLink resolved = MemoirKnowledge.ResolveInternalLink(doc, copy.Target!);
                if (!resolved.Found)
                {
                    warnList.Add($"Neplatný interní odkaz „{copy.Title ?? copy.Target}“ byl při založení ze šablony vynechán.");
                    continue;
                }
            }
            copiedNotes.Add(copy);
        }

        var page = new MemoirPage
        {
            Title = title,
            Modified = DateTimeOffset.Now,
            Mode = template.Mode,
            ParentId = parentTopic is not null && parentTopic.ParentId is null && notebook.Pages.Contains(parentTopic) ? parentTopic.Id : null,
            Notes = copiedNotes
        };
        notebook.Pages.Add(page);
        warnings = [.. warnList];
        return page;
    }

    public static MemoirTemplate SavePageAsTemplate(
        MemoirDocument doc,
        MemoirPage source,
        string name,
        string description = "",
        bool includeText = true,
        bool includeMedia = false)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > MemoirTemplate.MaxName)
            throw new InvalidDataException("Název šablony musí mít 1 až 80 znaků.");
        description = (description ?? "").Trim();
        if (description.Length > MemoirTemplate.MaxDescription)
            description = description[..MemoirTemplate.MaxDescription];
        doc.Templates ??= [];
        if (doc.Templates.Count >= MemoirTemplate.MaxCustom)
            throw new InvalidDataException("Dosáhli jste maximálního počtu vlastních šablon (32).");

        var notes = new List<MemoirNote>();
        foreach (MemoirNote n in source.Notes)
        {
            if (!includeMedia && n.Kind is NoteKind.Image or NoteKind.File) continue;
            MemoirNote copy = n.Copy();
            if (!includeText)
            {
                if (copy.Kind is NoteKind.Text or NoteKind.Sticky or NoteKind.Callout)
                {
                    copy.Rtf = "";
                    copy.Text = "";
                }
                else if (copy.Kind == NoteKind.Checklist && copy.Items is not null)
                {
                    copy.Items = [new MemoirItem { Text = "Položka 1" }];
                    copy.Text = MemoirNote.ItemsText(copy.Items);
                }
                else if (copy.Kind == NoteKind.Table && copy.Table is not null)
                {
                    var emptyRows = copy.Table.Rows.Select((row, r) => r == 0 && copy.Table.Header ? (string[])row.Clone() : new string[row.Length]).ToArray();
                    copy.Table = new MemoirTable(copy.Table.Header, copy.Table.Columns, emptyRows);
                    copy.Text = copy.Table.ToText();
                }
            }
            notes.Add(copy);
        }

        var tpl = new MemoirTemplate
        {
            Name = name,
            Description = description,
            Mode = source.Mode,
            Notes = notes
        };
        doc.Templates.Add(tpl);
        return tpl;
    }

    public static bool DeleteCustomTemplate(MemoirDocument doc, Guid templateId)
    {
        if (doc.Templates is null) return false;
        int removed = doc.Templates.RemoveAll(t => t.Id == templateId);
        if (doc.Templates.Count == 0) doc.Templates = null;
        return removed > 0;
    }

    // ---- 8 Built-in Templates --------------------------------------------------------------------------------------

    private static MemoirNote TextNote(string title, string text, int x = 24, int y = 24, int w = 520, int h = 110) => new()
    {
        Kind = NoteKind.Text, Title = title, Text = text, Rtf = "", X = x, Y = y, Width = w, Height = h
    };

    private static MemoirNote CalloutNote(CalloutKind kind, string title, string text, int x = 24, int y = 24) => new()
    {
        Kind = NoteKind.Callout, Callout = kind, Title = title, Text = text, Rtf = "", X = x, Y = y, Width = 520, Height = 100
    };

    private static MemoirNote StickyNote(string color, string title, string text, int x, int y) => new()
    {
        Kind = NoteKind.Sticky, Color = color, Title = title, Text = text, Rtf = "", X = x, Y = y, Width = 240, Height = 170
    };

    private static MemoirNote ChecklistNote(string title, string[] items, int x = 24, int y = 24)
    {
        var list = items.Select(i => new MemoirItem { Text = i }).ToList();
        return new()
        {
            Kind = NoteKind.Checklist, Title = title, Items = list, Text = MemoirNote.ItemsText(list), X = x, Y = y, Width = 520, Height = 150
        };
    }

    private static MemoirNote TableNote(string title, string[][] rows, int x = 24, int y = 24)
    {
        int cols = rows[0].Length;
        var columns = Enumerable.Range(0, cols).Select(_ => new MemoirColumn(160, CellAlign.Left)).ToArray();
        var table = new MemoirTable(Header: true, columns, rows);
        return new()
        {
            Kind = NoteKind.Table, Title = title, Table = table, Text = table.ToText(), X = x, Y = y, Width = 540, Height = 160
        };
    }

    public static MemoirTemplate ProjectNotes() => new()
    {
        Name = "Projektové poznámky",
        Description = "Cíl, milníky, úkoly a rozhodnutí.",
        Mode = PageMode.Page,
        Notes =
        [
            CalloutNote(CalloutKind.Info, "Cíl projektu", "Stručně popište, čeho má projekt dosáhnout a jak poznáme úspěch."),
            TableNote("Milníky", [["Etapa", "Termín", "Stav"], ["Zadání", "", "Rozpracováno"], ["Realizace", "", "Plánováno"], ["Předání", "", "Plánováno"]]),
            ChecklistNote("Hlavní úkoly", ["Upřesnit rozsah a priority", "Rozdělit kroky realizace", "Ověřit výsledek před vydáním"]),
            CalloutNote(CalloutKind.Decision, "Klíčová rozhodnutí", "Zapište schválená rozhodnutí a jejich důvod.")
        ]
    };

    public static MemoirTemplate MeetingNotes() => new()
    {
        Name = "Schůzka",
        Description = "Agenda, zápis, rozhodnutí a akční kroky.",
        Mode = PageMode.Page,
        Notes =
        [
            TextNote("Účastníci a program", "Datum:\nÚčastníci:\nTéma schůzky:"),
            TextNote("Zápis z jednání", "Hlavní body diskuse a poznámky…"),
            CalloutNote(CalloutKind.Decision, "Rozhodnutí", "Na čem jsme se dohodli."),
            ChecklistNote("Další kroky", ["Úkol 1 – odpovědná osoba", "Úkol 2 – termín"])
        ]
    };

    public static MemoirTemplate HowToGuide() => new()
    {
        Name = "Návod",
        Description = "Postup krok za krokem s upozorněním.",
        Mode = PageMode.Page,
        Notes =
        [
            TextNote("Účel návodu", "Kdy a k čemu tento postup použít."),
            CalloutNote(CalloutKind.Warning, "Před začátkem", "Zkontrolujte zálohy a oprávnění."),
            TextNote("Postup", "1. První krok\n2. Druhý krok\n3. Třetí krok"),
            ChecklistNote("Ověření výsledku", ["Výstup je kompletní", "Nevznikly chyby"])
        ]
    };

    public static MemoirTemplate StudyNote() => new()
    {
        Name = "Studijní poznámka",
        Description = "Klíčové pojmy, poznámky a kontrolní otázky.",
        Mode = PageMode.Page,
        Notes =
        [
            TextNote("Shrnutí tématu", "Hlavní myšlenky vlastními slovy…"),
            TableNote("Klíčové pojmy", [["Pojem", "Vysvětlení"], ["", ""], ["", ""]]),
            CalloutNote(CalloutKind.Tip, "Zapamatovat", "Nejdůležitější souvislost nebo pomůcka."),
            ChecklistNote("Otázky k zopakování", ["Umím vysvětlit základní princip?", "Mám konkrétní příklad z praxe?"])
        ]
    };

    public static MemoirTemplate ResearchNote() => new()
    {
        Name = "Výzkum",
        Description = "Otázka, porovnání zdrojů a závěr.",
        Mode = PageMode.Page,
        Notes =
        [
            CalloutNote(CalloutKind.Info, "Výzkumná otázka", "Co přesně zjišťujeme a podle jakých kritérií."),
            TableNote("Porovnání zdrojů / variant", [["Varianta", "Přínosy", "Rizika"], ["Varianta A", "", ""], ["Varianta B", "", ""]]),
            TextNote("Závěr a doporučení", "Shrnutí zjištění a navržený další krok.")
        ]
    };

    public static MemoirTemplate ChecklistTemplate() => new()
    {
        Name = "Checklist",
        Description = "Přehledný seznam položek k odškrtávání.",
        Mode = PageMode.Page,
        Notes =
        [
            ChecklistNote("Seznam úkolů", ["První položka", "Druhá položka", "Třetí položka"])
        ]
    };

    public static MemoirTemplate BrainstormBoard() => new()
    {
        Name = "Brainstorm",
        Description = "Nástěnka s barevnými lístky nápadů.",
        Mode = PageMode.Board,
        Notes =
        [
            StickyNote("blue", "Hlavní téma", "Jaký problém řešíme?", 280, 40),
            StickyNote("yellow", "Nápad 1", "První myšlenka…", 40, 240),
            StickyNote("green", "Nápad 2", "Druhá myšlenka…", 300, 240),
            StickyNote("orange", "Otázky", "Co potřebujeme ověřit?", 560, 240)
        ]
    };

    public static MemoirTemplate DailyJournal() => new()
    {
        Name = "Denní zápis",
        Description = "Priority dne, poznámky a večerní reflexe.",
        Mode = PageMode.Page,
        Notes =
        [
            ChecklistNote("Hlavní priority dne", ["Nejdůležitější úkol dne", "Druhá priorita", "Dokončit rozpracované"]),
            TextNote("Poznámky z dneška", "Zápisky, postřehy a nápady během dne…"),
            CalloutNote(CalloutKind.Quote, "Večerní reflexe", "Co se dnes povedlo a co přenést na zítřek.")
        ]
    };
}
