namespace RadimHub.Mastermind;

internal sealed record BuiltInTemplate(string Id, string Name, string Category, string Description, Func<Map> Create);

internal sealed record TemplateExportOptions(
    Guid[] SheetIds,
    bool KeepText = true,
    bool KeepStyles = true,
    bool IncludeNotes = false,
    bool IncludeAttachments = false,
    bool IncludePictures = true);

internal static class MapTemplates
{
    public static readonly BuiltInTemplate[] BuiltIn =
    [
        new("plan", "Plán projektu", "Plánování", "Cíl, milníky, úkoly a rizika projektu.", Plan),
        new("meeting", "Porada", "Organizace", "Program, rozhodnutí a další kroky.", Meeting),
        new("brainstorming", "Brainstorming", "Kreativita", "Paprsková mapa pro rychlé generování nápadů.", Brainstorming),
        new("decision", "Rozhodování", "Analýza", "Možnosti, kritéria, přínosy a rizika.", Decision),
        new("study", "Studijní přehled", "Kreativita", "Klíčové pojmy, zdroje, příklady a otázky.", Study),
        new("organization", "Organizační struktura", "Organizace", "Vedení, oddělení a odpovědnosti týmu.", Organization),
        new("ishikawa", "Ishikawa – příčiny", "Analýza", "Diagram rybí kosti pro analýzu kořenových příčin.", Ishikawa),
        new("timeline", "Časová osa / Roadmapa", "Plánování", "Etapy Q1–Q4 na přehledné časové ose.", Timeline),
        new("process-flow", "Procesní diagram", "Postup", "Kroky postupu s rozhodnutím Ano/Ne a návratovou šipkou.", ProcessFlow),
        new("decision-tree", "Rozhodovací strom", "Postup", "Rozhodovací větvení pro rychlé vyhodnocení variant.", DecisionTree),
        new("customer-journey", "Zákaznická cesta", "Postup", "Vodorovná procesní řada fází zkušenosti zákazníka.", CustomerJourney),
        new("swot", "SWOT", "Analýza", "Čtyři pole silných a slabých stránek, příležitostí a hrozeb.", Swot),
        new("eisenhower", "Eisenhowerova matice", "Plánování", "Matice priorit podle naléhavosti a důležitosti.", Eisenhower),
        new("pdca", "PDCA", "Postup", "Cyklus neustálého zlepšování: Plánovat, Provést, Ověřit, Jednat.", Pdca),
        new("dependency-network", "Síť závislostí", "Souvislosti", "Volná síť propojených témat a závislostí bez povinného středu.", DependencyNetwork),
        new("app-architecture", "Architektura aplikace", "Souvislosti", "Vrstvy a komponenty aplikace s tvary Databáze, Data a Příprava.", AppArchitecture),
        new("pestle", "PESTLE", "Analýza", "Analýza vnějšího prostředí v šesti oblastech: politické, ekonomické, sociální, technologické, právní a ekologické.", Pestle),
        new("project-plan", "Projektový plán", "Plánování", "Strukturovaný plán projektu po etapách, milnících, úkolech a rizicích.", ProjectPlan),
        new("product-roadmap", "Produktová roadmapa", "Plánování", "Časová osa rozvoje produktu napříč kvartály Q1–Q4 s konkrétními dodávkami.", ProductRoadmap),
        new("option-comparison", "Porovnání variant", "Analýza", "Přehledné srovnání variant podle přínosů, nákladů a rizik před rozhodnutím.", OptionComparison),
        new("family-tree", "Rodokmen", "Organizace", "Třígenerační rodokmen s páry, daty narození a přehledným generačním členěním.", FamilyTree),
        new("venn-diagram", "Vennův diagram", "Analýza", "Tři překrývající se kruhy se samostatnými prvky i společným průnikem.", VennDiagram),
        new("concentric-circles", "Soustředné kruhy", "Souvislosti", "Jádro ve středu a soustředné vrstvy témat rozvíjející se směrem ven.", ConcentricCircles),
        new("pie-chart", "Koláčový graf", "Analýza", "Rozdělení celku na barevné výseče s váhami a automatickými procenty.", PieChart)
    ];

    public static Map Plan() => Create("Plán projektu", Structure.Mind, MapTheme.Forest,
        ["Cíl", "Milníky", "Úkoly", "Rizika"], BranchPalette.BuiltIn[0]);

    public static Map Meeting() => Create("Porada", Structure.Tree, MapTheme.Blue,
        ["Program", "Rozhodnutí", "Další kroky"]);

    public static Map Brainstorming() => Create("Hlavní myšlenka", Structure.Radial, MapTheme.Nordic,
        ["Nápady", "Inspirace", "Příležitosti", "Otázky", "Další směry"], BranchPalette.BuiltIn[3]);

    public static Map Decision() => Create("Rozhodnutí", Structure.Tree, MapTheme.Slate,
        ["Varianta A", "Varianta B", "Kritéria", "Rizika a dopady"]);

    public static Map Study() => Create("Studijní téma", Structure.Mind, MapTheme.Sand,
        ["Klíčové pojmy", "Zdroje", "Příklady", "Otázky ke zkoušce"], BranchPalette.BuiltIn[2]);

    public static Map Organization() => Create("Organizace", Structure.Organization, MapTheme.Blue,
        ["Vedení", "Vývoj", "Provoz", "Podpora"]);

    public static Map Ishikawa() => Create("Problém / Efekt", Structure.Ishikawa, MapTheme.Rose,
        ["Lidé", "Procesy", "Technologie", "Prostředí", "Materiál"]);

    public static Map Timeline() => Create("Roadmapa", Structure.Timeline, MapTheme.Night,
        ["Q1 – Příprava", "Q2 – Realizace", "Q3 – Ověření", "Q4 – Vydání"], BranchPalette.BuiltIn[1]);

    public static Map ProcessFlow()
    {
        var map = Map.New() with { Layout = Structure.Process, Direction = ProcessDirection.TopDown, Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "Přijmout požadavek", InheritStyle = false,
            Style = new Style { Shape = Shape.Capsule, Fill = 0xe8f5ee, Border = 0x2e7d52, Weight = 2, Ink = 0x163a27, Bold = true, Size = 15, Padding = 12, Line = 0x64748b }
        });
        map = map.Add(map.RootId, default, out var data).Change([data], n => n with
        {
            Text = "Zapsat podklady", InheritStyle = false,
            Style = new Style { Shape = Shape.Data, Fill = 0xf1f5f9, Border = 0x64748b, Weight = 2, Ink = 0x1e293b, Size = 14, Padding = 11, Line = 0x64748b }
        });
        map = map.Add(data, default, out var check).Change([check], n => n with
        {
            Text = "Úplné\npodklady?", InheritStyle = false,
            Style = new Style { Shape = Shape.Decision, Fill = 0xfff8e6, Border = 0xd97706, Weight = 2, Ink = 0x78350f, Bold = true, Size = 14, Padding = 10, Line = 0x64748b }
        });
        map = map.Add(check, default, out var work).Change([work], n => n with
        {
            Text = "Zpracovat", IncomingLabel = "Ano", InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xeff6ff, Border = 0x2563eb, Weight = 2, Ink = 0x1e3a8a, Size = 14, Padding = 11, Line = 0x2e7d52 }
        });
        map = map.Add(check, default, out var ask).Change([ask], n => n with
        {
            Text = "Vyžádat doplnění", IncomingLabel = "Ne", InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xfff1f2, Border = 0xe11d48, Weight = 2, Ink = 0x881337, Size = 14, Padding = 11, Line = 0xe11d48 }
        });
        map = map.Add(work, default, out var done).Change([done], n => n with
        {
            Text = "Uzavřít případ", InheritStyle = false,
            Style = new Style { Shape = Shape.Capsule, Fill = 0xe0f2fe, Border = 0x0284c7, Weight = 2, Ink = 0x0c4a6e, Bold = true, Size = 15, Padding = 12, Line = 0x64748b }
        });
        return map with
        {
            Relations = [new Relation(ask, data) { Label = "Doplněno", Route = ConnectorRoute.Orthogonal, Color = 0xe11d48, Stroke = Stroke.Dashed, Arrows = ArrowEnds.End }]
        };
    }

    public static Map DecisionTree()
    {
        var map = Map.New() with { Layout = Structure.Process, Direction = ProcessDirection.TopDown, Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "Rozhodnutí\n(priorita)", InheritStyle = false,
            Style = new Style { Shape = Shape.Decision, Fill = 0xfff8e6, Border = 0xd97706, Weight = 2, Ink = 0x78350f, Bold = true, Size = 14, Padding = 10, Line = 0x64748b }
        });
        map = map.Add(map.RootId, default, out var fast).Change([fast], n => n with
        {
            Text = "Rychlá oprava?", IncomingLabel = "Ano", InheritStyle = false,
            Style = new Style { Shape = Shape.Decision, Fill = 0xfff8e6, Border = 0xd97706, Weight = 2, Ink = 0x78350f, Bold = true, Size = 14, Padding = 10, Line = 0x2e7d52 }
        });
        map = map.Add(map.RootId, default, out var later).Change([later], n => n with
        {
            Text = "Zařadit do plánu", IncomingLabel = "Ne", InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xf1f5f9, Border = 0x64748b, Weight = 2, Ink = 0x1e293b, Size = 14, Padding = 11, Line = 0x64748b }
        });
        map = map.Add(fast, default, out var doNow).Change([doNow], n => n with
        {
            Text = "Vyřešit ihned", IncomingLabel = "Ano", InheritStyle = false,
            Style = new Style { Shape = Shape.Capsule, Fill = 0xe8f5ee, Border = 0x16a34a, Weight = 2, Ink = 0x14532d, Bold = true, Size = 14, Padding = 11, Line = 0x16a34a }
        });
        map = map.Add(fast, default, out var spec).Change([spec], n => n with
        {
            Text = "Sepsat zadání", IncomingLabel = "Ne", InheritStyle = false,
            Style = new Style { Shape = Shape.Document, Fill = 0xeff6ff, Border = 0x2563eb, Weight = 2, Ink = 0x1e3a8a, Size = 14, Padding = 11, Line = 0x2563eb }
        });
        return map;
    }

    public static Map CustomerJourney()
    {
        var map = Map.New() with { Layout = Structure.Process, Direction = ProcessDirection.LeftRight, Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "1. Povědomí", InheritStyle = false,
            Style = new Style { Shape = Shape.Capsule, Fill = 0xeff6ff, Border = 0x2563eb, Weight = 2, Ink = 0x1e3a8a, Bold = true, Size = 14, Padding = 12, Line = 0x2563eb }
        });
        (string Title, int Fill, int Border, int Ink)[] steps =
        [
            ("2. Zájem", 0xf0fdf4, 0x16a34a, 0x14532d),
            ("3. Nákup", 0xfffbeb, 0xd97706, 0x78350f),
            ("4. Používání", 0xf5f3ff, 0x7c3aed, 0x4c1d95),
            ("5. Věrnost", 0xe0f2fe, 0x0284c7, 0x0c4a6e)
        ];
        Guid prev = map.RootId;
        foreach (var (title, fill, border, ink) in steps)
        {
            map = map.Add(prev, default, out var next).Change([next], n => n with
            {
                Text = title, InheritStyle = false,
                Style = new Style { Shape = Shape.Rounded, Fill = fill, Border = border, Weight = 2, Ink = ink, Bold = true, Size = 14, Padding = 11, Line = border }
            });
            prev = next;
        }
        return map;
    }

    public static Map Swot()
    {
        var map = StructureRules.SwitchToVariant(Map.New(), StructureVariant.Swot) with { Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "SWOT analýza", InheritStyle = false,
            Style = new Style { Shape = Shape.Capsule, Fill = 0x182e53, Ink = 0xffffff, Weight = 0, Bold = true, Size = 18, Padding = 12 }
        });
        string[][] items =
        [
            ["Zkušený tým", "Stabilní zázemí"],
            ["Omezená kapacita", "Ruční procesy"],
            ["Nový trh", "Automatizace"],
            ["Silná konkurence", "Růst nákladů"]
        ];
        var quads = map.Nodes.Where(n => n.ParentId == map.RootId).OrderBy(n => n.Order).ToArray();
        for (int i = 0; i < quads.Length && i < items.Length; i++)
        {
            foreach (var txt in items[i])
                map = map.Add(quads[i].Id, default, out var cid).Change([cid], n => n with
                {
                    Text = txt, InheritStyle = false,
                    Style = new Style { Shape = Shape.Rounded, Fill = 0xffffff, Border = 0xcbd5e1, Weight = 1, Ink = 0x1e293b, Size = 13, Padding = 8, Align = Alignment.Left }
                });
        }
        return map;
    }

    public static Map Eisenhower()
    {
        var map = StructureRules.SwitchToVariant(Map.New(), StructureVariant.PriorityMatrix) with { Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "Eisenhowerova matice", InheritStyle = false,
            Style = new Style { Shape = Shape.Capsule, Fill = 0x182e53, Ink = 0xffffff, Weight = 0, Bold = true, Size = 18, Padding = 12 }
        });
        string[][] items =
        [
            ["Kritická chyba", "Termín dnes"],
            ["Strategický plán", "Vzdělávání"],
            ["Rutinní report", "Domluva schůzky"],
            ["Zbytečné schůzky"]
        ];
        var quads = map.Nodes.Where(n => n.ParentId == map.RootId).OrderBy(n => n.Order).ToArray();
        for (int i = 0; i < quads.Length && i < items.Length; i++)
        {
            foreach (var txt in items[i])
                map = map.Add(quads[i].Id, default, out var cid).Change([cid], n => n with
                {
                    Text = txt, InheritStyle = false,
                    Style = new Style { Shape = Shape.Rounded, Fill = 0xffffff, Border = 0xcbd5e1, Weight = 1, Ink = 0x1e293b, Size = 13, Padding = 8, Align = Alignment.Left }
                });
        }
        return map;
    }

    public static Map Pdca()
    {
        var map = Map.New() with { Layout = Structure.Cycle, Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "PDCA", Subtitle = "Neustálé zlepšování", InheritStyle = false,
            Style = new Style { Shape = Shape.Ellipse, Fill = 0x182e53, Ink = 0xffffff, Weight = 0, Bold = true, Size = 18, Padding = 14 }
        });
        (string Title, int Fill, string[] Subs)[] phases =
        [
            ("Plánovat", 0x2563eb, ["Stanovit cíl", "Určit metriky"]),
            ("Provést", 0x16a34a, ["Spustit změnu", "Sbírat data"]),
            ("Ověřit", 0xd97706, ["Porovnat výsledky", "Najít odchylky"]),
            ("Jednat", 0x7c3aed, ["Ukotvit standard", "Upravit postup"])
        ];
        foreach (var (title, fill, subs) in phases)
        {
            map = map.Add(map.RootId, default, out var pid).Change([pid], n => n with
            {
                Text = title, InheritStyle = false,
                Style = new Style { Shape = Shape.Capsule, Fill = fill, Ink = 0xffffff, Line = fill, Weight = 0, Bold = true, Size = 15, Padding = 12 }
            });
            foreach (var sub in subs)
            {
                map = map.Add(pid, default, out var sid).Change([sid], n => n with
                {
                    Text = sub, InheritStyle = false,
                    Style = new Style { Shape = Shape.Rounded, Fill = 0xffffff, Border = fill, Line = fill, Weight = 1, Ink = 0x1e293b, Size = 13, Padding = 8 }
                });
            }
        }
        return map;
    }

    public static Map DependencyNetwork()
    {
        var map = Geometry.Switch(Map.New(), Structure.Network) with { Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "Zadání", Manual = new Position(-220, -60), InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xeff6ff, Border = 0x2563eb, Weight = 2, Ink = 0x1e3a8a, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(20, -110), out var design).Change([design], n => n with
        {
            Text = "Návrh", InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xf0fdf4, Border = 0x16a34a, Weight = 2, Ink = 0x14532d, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(20, 70), out var data).Change([data], n => n with
        {
            Text = "Datový model", InheritStyle = false,
            Style = new Style { Shape = Shape.Database, Fill = 0xf5f3ff, Border = 0x7c3aed, Weight = 2, Ink = 0x4c1d95, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(260, -20), out var impl).Change([impl], n => n with
        {
            Text = "Implementace", InheritStyle = false,
            Style = new Style { Shape = Shape.Preparation, Fill = 0xfffbeb, Border = 0xd97706, Weight = 2, Ink = 0x78350f, Bold = true, Size = 14, Padding = 11 }
        });
        return map with
        {
            Relations =
            [
                new Relation(map.RootId, design) { Label = "Vstup", Route = ConnectorRoute.Straight, Stroke = Stroke.Solid, Color = 0x2563eb },
                new Relation(map.RootId, data) { Label = "Požadavky", Route = ConnectorRoute.Straight, Stroke = Stroke.Solid, Color = 0x7c3aed },
                new Relation(design, impl) { Label = "Podklad", Route = ConnectorRoute.Straight, Stroke = Stroke.Solid, Color = 0x16a34a },
                new Relation(data, impl) { Label = "Schéma", Route = ConnectorRoute.Straight, Stroke = Stroke.Solid, Color = 0xd97706 }
            ]
        };
    }

    public static Map AppArchitecture()
    {
        var map = Geometry.Switch(Map.New(), Structure.Network) with { Background = 0xf8fafc };
        map = map.Change([map.RootId], n => n with
        {
            Text = "Web / Desktop", Manual = new Position(-230, 0), InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xeff6ff, Border = 0x2563eb, Weight = 2, Ink = 0x1e3a8a, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(10, -80), out var api).Change([api], n => n with
        {
            Text = "API služba", InheritStyle = false,
            Style = new Style { Shape = Shape.Preparation, Fill = 0xf0fdf4, Border = 0x16a34a, Weight = 2, Ink = 0x14532d, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(10, 95), out var auth).Change([auth], n => n with
        {
            Text = "Ověření", InheritStyle = false,
            Style = new Style { Shape = Shape.Rounded, Fill = 0xfffbeb, Border = 0xd97706, Weight = 2, Ink = 0x78350f, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(260, -80), out var db).Change([db], n => n with
        {
            Text = "Databáze", InheritStyle = false,
            Style = new Style { Shape = Shape.Database, Fill = 0xf5f3ff, Border = 0x7c3aed, Weight = 2, Ink = 0x4c1d95, Bold = true, Size = 14, Padding = 11 }
        });
        map = map.Add(null, new Position(260, 95), out var storage).Change([storage], n => n with
        {
            Text = "Soubory / Logy", InheritStyle = false,
            Style = new Style { Shape = Shape.Data, Fill = 0xf1f5f9, Border = 0x475569, Weight = 2, Ink = 0x1e293b, Bold = true, Size = 14, Padding = 11 }
        });
        return map with
        {
            Relations =
            [
                new Relation(map.RootId, api) { Label = "HTTPS", Route = ConnectorRoute.Straight, Stroke = Stroke.Solid, Color = 0x2563eb },
                new Relation(map.RootId, auth) { Label = "Token", Route = ConnectorRoute.Curve, Stroke = Stroke.Dashed, Color = 0xd97706 },
                new Relation(api, db) { Label = "SQL", Route = ConnectorRoute.Straight, Stroke = Stroke.Solid, Color = 0x7c3aed },
                new Relation(api, storage) { Label = "Zápis", Route = ConnectorRoute.Orthogonal, Stroke = Stroke.Solid, Color = 0x475569 }
            ]
        };
    }

    public static Map Pestle() => CreateNested("PESTLE analýza", Structure.Mind, MapTheme.Executive,
        [
            ("Politické", ["Regulace a dotace", "Stabilita prostředí"]),
            ("Ekonomické", ["Inflace a sazby", "Kupní síla"]),
            ("Sociální", ["Chování zákazníků", "Demografie"]),
            ("Technologické", ["Automatizace", "Nové nástroje"]),
            ("Právní", ["Ochrana dat", "Pracovní právo"]),
            ("Ekologické", ["Udržitelnost", "Energetika"])
        ], BranchPalette.Corporate);

    public static Map ProjectPlan() => CreateNested("Projektový plán", Structure.Tree, MapTheme.NordicPro,
        [
            ("1. Zadání a cíl", ["Rozsah a výstupy", "Rozpočet a termín"]),
            ("2. Příprava a návrh", ["Architektura", "Rozdělení úkolů"]),
            ("3. Realizace", ["Hlavní milníky", "Průběžné testy"]),
            ("4. Předání a provoz", ["Dokumentace", "Rizika a zálohy"])
        ], BranchPalette.Arctic);

    public static Map ProductRoadmap() => CreateNested("Produktová roadmapa", Structure.Timeline, MapTheme.Midnight,
        [
            ("Q1 – Základ", ["Jádro funkcí", "První uživatelé"]),
            ("Q2 – Rozšíření", ["Nové moduly", "Exporty a tisk"]),
            ("Q3 – Automatizace", ["Šablony a makra", "Rychlost a ergonomie"]),
            ("Q4 – Škálování", ["Stabilizace", "Plán dalšího roku"])
        ], BranchPalette.DeepOcean);

    public static Map OptionComparison() => CreateNested("Porovnání variant", Structure.Tree, MapTheme.Vintage,
        [
            ("Varianta A", ["Přínosy", "Náklady a čas", "Rizika"]),
            ("Varianta B", ["Přínosy", "Náklady a čas", "Rizika"]),
            ("Varianta C", ["Přínosy", "Náklady a čas", "Rizika"]),
            ("Kritéria výběru", ["Cena", "Spolehlivost", "Údržba"]),
            ("Doporučení", ["Zvolená varianta", "Další krok"])
        ], BranchPalette.WarmEarth);

    public static Map FamilyTree()
    {
        var map = Map.New() with { Layout = Structure.FamilyTree };
        map = map.Change([map.RootId], n => n with { Text = "Karel Novák", BirthDate = "1946", DeathDate = "2022", InheritStyle = true });
        map = map.AddPartner(map.RootId, out var anna).Change([anna], n => n with { Text = "Anna Nováková", BirthDate = "1949", InheritStyle = true });

        map = map.Add(map.RootId, default, out var petr).Change([petr], n => n with { Text = "Petr Novák", BirthDate = "1974", InheritStyle = true });
        map = map.AddPartner(petr, out var jana).Change([jana], n => n with { Text = "Jana Nováková", BirthDate = "1976", InheritStyle = true });

        map = map.Add(map.RootId, default, out var eva).Change([eva], n => n with { Text = "Eva Svobodová", BirthDate = "1978", InheritStyle = true });
        map = map.AddPartner(eva, out var tomas).Change([tomas], n => n with { Text = "Tomáš Svoboda", BirthDate = "1975", InheritStyle = true });

        map = map.Add(petr, default, out var lukas).Change([lukas], n => n with { Text = "Lukáš Novák", BirthDate = "2002", InheritStyle = true });
        map = map.Add(petr, default, out var klara).Change([klara], n => n with { Text = "Klára Nováková", BirthDate = "2005", InheritStyle = true });
        map = map.Add(eva, default, out var matej).Change([matej], n => n with { Text = "Matěj Svoboda", BirthDate = "2006", InheritStyle = true });

        map = MapTheme.Sand.Apply(map);
        return map.Change([map.RootId], n => n with { Style = n.Style with { Shape = Shape.Rounded }, LocalStyle = new StyleOverride { Shape = Shape.Rounded } });
    }

    public static Map VennDiagram()
    {
        var map = Map.New() with { Layout = Structure.Venn };
        map = map.Change([map.RootId], n => n with { Text = "Návrh produktu", InheritStyle = true });

        map = map.Add(map.RootId, default, out var tech).Change([tech], n => n with
        {
            Text = "Technologie", InheritStyle = false,
            Style = new Style { Fill = 0x2563eb, Ink = 0xffffff, Line = 0x2563eb, Border = 0x2563eb, Weight = 0, Bold = true, Size = 15, Padding = 10 }
        });
        map = map.Add(map.RootId, default, out var users).Change([users], n => n with
        {
            Text = "Uživatelé", InheritStyle = false,
            Style = new Style { Fill = 0x059669, Ink = 0xffffff, Line = 0x059669, Border = 0x059669, Weight = 0, Bold = true, Size = 15, Padding = 10 }
        });
        map = map.Add(map.RootId, default, out var biz).Change([biz], n => n with
        {
            Text = "Byznys", InheritStyle = false,
            Style = new Style { Fill = 0xd97706, Ink = 0xffffff, Line = 0xd97706, Border = 0xd97706, Weight = 0, Bold = true, Size = 15, Padding = 10 }
        });

        map = map.Add(tech, default, out var t1).Change([t1], n => n with { Text = "Architektura" });
        map = map.Add(tech, default, out var t2).Change([t2], n => n with { Text = "Spolehlivost" });
        map = map.Add(users, default, out var u1).Change([u1], n => n with { Text = "Jednoduchost" });
        map = map.Add(users, default, out var u2).Change([u2], n => n with { Text = "Přístupnost" });
        map = map.Add(biz, default, out var b1).Change([b1], n => n with { Text = "Udržitelnost" });
        map = map.Add(biz, default, out var b2).Change([b2], n => n with { Text = "Návratnost" });
        map = map.Add(tech, default, out var shared).Change([shared], n => n with
        {
            Text = "Skvělý produkt",
            Tags = [new NodeTag("Společné", 0x7c3aed)]
        });

        return MapTheme.NordicPro.Apply(map);
    }

    public static Map ConcentricCircles()
    {
        var map = Map.New() with { Layout = Structure.Concentric };
        map = map.Change([map.RootId], n => n with { Text = "Jádro produktu", InheritStyle = true });
        (string Layer, int Fill, string[] Items)[] rings =
        [
            ("Jádrové funkce", 0x2563eb, ["Editor map", "Rychlé vyhledávání", "Offline data"]),
            ("Rozšíření", 0x059669, ["Export PDF a SVG", "Šablony", "Motivy a palety"]),
            ("Ekosystém", 0xd97706, ["Výměnný JSON", "Zálohování", "Napojení na Hub"])
        ];
        foreach (var (layer, fill, items) in rings)
        {
            map = map.Add(map.RootId, default, out var lid).Change([lid], n => n with
            {
                Text = layer, InheritStyle = false,
                Style = new Style { Fill = fill, Ink = 0xffffff, Line = fill, Border = fill, Weight = 0, Bold = true, Size = 14, Padding = 10 }
            });
            foreach (var item in items)
                map = map.Add(lid, default, out var cid).Change([cid], n => n with { Text = item, InheritStyle = true });
        }
        return MapTheme.Blue.Apply(map);
    }

    public static Map PieChart()
    {
        var map = Map.New() with { Layout = Structure.PieChart };
        map = map.Change([map.RootId], n => n with { Text = "Rozpočet projektu", InheritStyle = true });
        (string Name, double Weight, int Fill, string[] Sub)[] slices =
        [
            ("Vývoj", 45, 0x2563eb, ["Jádro a UI", "Testování"]),
            ("Provoz a cloud", 25, 0x059669, ["Hosting a zálohy"]),
            ("Design a UX", 18, 0xd97706, ["Návrh obrazovek"]),
            ("Rezerva", 12, 0x7c3aed, [])
        ];
        foreach (var (name, weight, fill, subs) in slices)
        {
            map = map.Add(map.RootId, default, out var sid).Change([sid], n => n with
            {
                Text = name, WeightValue = weight, InheritStyle = false,
                Style = new Style { Fill = fill, Ink = 0xffffff, Line = fill, Border = fill, Weight = 0, Bold = true, Size = 14, Padding = 10 }
            });
            foreach (var sub in subs)
                map = map.Add(sid, default, out var cid).Change([cid], n => n with { Text = sub });
        }
        return MapTheme.Executive.Apply(map);
    }

    private static Map CreateNested(string title, Structure layout, MapTheme theme, (string Branch, string[] Items)[] branches, BranchPalette? palette = null)
    {
        var map = Map.New();
        map = map.Change([map.RootId], n => n with { Text = title, InheritStyle = true });
        foreach (var (branch, items) in branches)
        {
            map = map.Add(map.RootId, default, out var bid).Change([bid], n => n with { Text = branch, InheritStyle = true });
            foreach (var item in items)
                map = map.Add(bid, default, out var cid).Change([cid], n => n with { Text = item, InheritStyle = true });
        }
        map = theme.Apply(Geometry.Switch(map, layout));
        if (palette != null)
            map = map with { StyleRules = new SheetStyleRules([], palette) };
        return map;
    }

    private static Map Create(string title, Structure layout, MapTheme theme, string[] topics, BranchPalette? palette = null)
    {
        var map = Map.New();
        map = map.Change([map.RootId], n => n with { Text = title, InheritStyle = true });
        foreach (var topic in topics)
            map = map.Add(map.RootId, default, out var id).Change([id], n => n with { Text = topic, InheritStyle = true });
        map = theme.Apply(Geometry.Switch(map, layout));
        if (palette != null)
            map = map with { StyleRules = new SheetStyleRules([], palette) };
        return map;
    }

    public static Map CreateTemplateFromMap(Map source, TemplateExportOptions options)
    {
        var selectedSheetIds = (options.SheetIds is { Length: > 0 } ? options.SheetIds : source.Sheets.Select(s => s.SheetId).ToArray()).ToHashSet();
        var keptSheets = source.Sheets.Where(s => selectedSheetIds.Contains(s.SheetId)).ToArray();
        if (keptSheets.Length == 0) keptSheets = [source.Active];
        return CloneWithFreshIdentities(keptSheets, options);
    }

    public static Map Instantiate(Map template)
    {
        var allSheets = template.Sheets.ToArray();
        var fullOptions = new TemplateExportOptions(
            allSheets.Select(s => s.SheetId).ToArray(),
            KeepText: true, KeepStyles: true, IncludeNotes: true, IncludeAttachments: true, IncludePictures: true);
        return CloneWithFreshIdentities(allSheets, fullOptions);
    }

    /// <summary>Nezávislá kopie dokumentu: nové identity, odkazy na sebe sama vedou do kopie, ostatní zůstanou.</summary>
    public static Map Duplicate(Map source, string locator)
    {
        var sheets = source.Sheets.ToArray();
        return CloneWithFreshIdentities(sheets, new(sheets.Select(s => s.SheetId).ToArray(),
            IncludeNotes: true, IncludeAttachments: true), (source.DocumentId, locator));
    }

    private static Map CloneWithFreshIdentities(Sheet[] sheets, TemplateExportOptions opt, (Guid Document, string Locator)? self = null)
    {
        var newDocId = Guid.NewGuid();
        var sheetIdMap = sheets.ToDictionary(s => s.SheetId, _ => Guid.NewGuid());
        var nodeIdMap = new Dictionary<Guid, Guid>();
        foreach (var s in sheets)
            foreach (var n in s.Nodes)
                nodeIdMap[n.Id] = Guid.NewGuid();

        var clonedSheets = new List<Sheet>(sheets.Length);
        for (int i = 0; i < sheets.Length; i++)
        {
            var s = sheets[i];
            Guid newSheetId = sheetIdMap[s.SheetId];
            Guid newRootId = nodeIdMap[s.RootId];

            var newNodes = s.Nodes.Select(n =>
            {
                Guid newId = nodeIdMap[n.Id];
                Guid? newParent = n.ParentId is Guid p && nodeIdMap.TryGetValue(p, out var np) ? np : null;
                Guid? newPartner = n.PartnerId is Guid part && nodeIdMap.TryGetValue(part, out var npart) ? npart : null;
                InternalLink? link = RemapTemplateLink(n.InternalLink, sheetIdMap, nodeIdMap) ?? (self == null ? null : n.InternalLink);
                if (self is { } own && link is { Kind: InternalLinkKind.Document } && link.TargetDocumentId == own.Document)
                    link = link with
                    {
                        TargetDocumentId = newDocId,
                        DocumentLocator = own.Locator,
                        TargetSheetId = link.TargetSheetId is Guid sid && sheetIdMap.TryGetValue(sid, out var ns) ? ns : link.TargetSheetId,
                        TargetNodeId = link.TargetNodeId is Guid nid && nodeIdMap.TryGetValue(nid, out var nn) ? nn : link.TargetNodeId
                    };
                var cloned = n with
                {
                    Id = newId,
                    ParentId = newParent,
                    PartnerId = newPartner,
                    Text = opt.KeepText ? n.Text : (n.Id == s.RootId ? "Centrální téma" : "Téma"),
                    Subtitle = opt.KeepText ? n.Subtitle : "",
                    BirthDate = opt.KeepText ? n.BirthDate : "",
                    DeathDate = opt.KeepText ? n.DeathDate : "",
                    Note = opt.IncludeNotes ? n.Note : "",
                    RichNote = opt.IncludeNotes ? n.RichNote : null,
                    Attachments = opt.IncludeAttachments
                        ? n.Attachments.Select(a => a with { Id = Guid.NewGuid() }).ToArray()
                        : [],
                    HasPicture = opt.IncludePictures && n.HasPicture,
                    Picture = opt.IncludePictures ? n.Picture : null,
                    InternalLink = link
                };
                if (!opt.KeepStyles)
                {
                    cloned = cloned with
                    {
                        Style = n.Id == s.RootId ? MapTheme.Blue.Root : n.ParentId == s.RootId ? MapTheme.Blue.Main : MapTheme.Blue.Topic,
                        InheritStyle = true,
                        LocalStyle = null,
                        BranchStyle = null
                    };
                }
                return cloned;
            }).ToArray();

            var newRelations = s.Relations
                .Where(r => nodeIdMap.ContainsKey(r.From) && nodeIdMap.ContainsKey(r.To))
                .Select(r => r with { From = nodeIdMap[r.From], To = nodeIdMap[r.To] })
                .ToArray();

            var newGraphics = s.Graphics
                .Select(g => g with
                {
                    Id = Guid.NewGuid(),
                    Members = g.Members.Where(nodeIdMap.ContainsKey).Select(m => nodeIdMap[m]).ToArray()
                })
                .Where(g => g.Members.Length > 0)
                .ToArray();

            var clonedSheet = new Sheet(
                newSheetId, newRootId, newNodes, s.Name, i, s.Layout,
                opt.KeepStyles ? s.Background : MapTheme.Blue.Background,
                newRelations,
                opt.KeepStyles ? s.Theme : MapTheme.Blue)
            {
                Graphics = newGraphics,
                ViewMode = s.ViewMode,
                StyleRules = opt.KeepStyles ? s.StyleRules : null,
                Direction = s.Direction,
                AxisLabels = s.AxisLabels
            };
            clonedSheets.Add(clonedSheet);
        }

        var first = clonedSheets[0];
        var map = new Map(newDocId, first.SheetId, first.RootId, first.Nodes)
        {
            Name = first.Name,
            Order = first.Order,
            Layout = first.Layout,
            Direction = first.Direction,
            AxisLabels = first.AxisLabels,
            Background = first.Background,
            Relations = first.Relations,
            Graphics = first.Graphics,
            Theme = first.Theme,
            ViewMode = first.ViewMode,
            StyleRules = first.StyleRules,
            Others = clonedSheets.Skip(1).ToArray()
        };
        map.Validate();
        return map;
    }

    private static InternalLink? RemapTemplateLink(InternalLink? link, Dictionary<Guid, Guid> sheetMap, Dictionary<Guid, Guid> nodeMap)
    {
        if (link == null) return null;
        return link.Kind switch
        {
            InternalLinkKind.Node => link.TargetNodeId is Guid nid && nodeMap.TryGetValue(nid, out var newNid)
                ? link with
                {
                    TargetNodeId = newNid,
                    TargetSheetId = link.TargetSheetId is Guid sid && sheetMap.TryGetValue(sid, out var newSid) ? newSid : null
                }
                : null,
            InternalLinkKind.Sheet => link.TargetSheetId is Guid sid && sheetMap.TryGetValue(sid, out var newSid)
                ? link with { TargetSheetId = newSid }
                : null,
            _ => link
        };
    }
}
