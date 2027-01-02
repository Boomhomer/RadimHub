using RadimHub.Controls;

namespace RadimHub.Modules.Arcade.Memory;

public enum FlipOutcome { Ignored, FirstCard, Match, Mismatch }

/// <summary>
/// Pexeso (Memory) game engine powered by RadimNexus's 151-icon vector IconCatalog.
/// Supports instant mismatch resolution on next click, combo streaks, pair peek hints and persistence.
/// </summary>
public sealed class MemoryGame
{
    public MemorySize Size { get; }
    public MemoryDeck Deck { get; }
    public int Cols { get; }
    public int Rows { get; }
    public int TotalPairs { get; }
    public int TotalCards => Cols * Rows;

    public string[] IconIds { get; }
    public string[] IconNames { get; }
    public bool[] Matched { get; }

    public int FirstOpen { get; private set; } = -1;
    public int SecondOpen { get; private set; } = -1;
    public bool PendingMismatch => FirstOpen >= 0 && SecondOpen >= 0;

    public int Moves { get; private set; }
    public int MatchedPairs { get; private set; }
    public int CurrentStreak { get; private set; }
    public int BestStreak { get; private set; }
    public int ElapsedSeconds { get; set; }
    public int HintsUsed { get; private set; }
    public bool Paused { get; set; }
    public bool Completed => MatchedPairs >= TotalPairs;

    public MemoryGame(MemorySize size, MemoryDeck deck, int? seed = null)
    {
        Size = size;
        Deck = deck;
        var spec = MemoryInfo.Spec(size);
        Cols = spec.Cols;
        Rows = spec.Rows;
        TotalPairs = spec.Pairs;

        Random rng = seed is { } s ? new Random(s) : Random.Shared;
        CatalogIcon[] pool = SelectPool(deck);
        List<CatalogIcon> shuffledPool = [.. pool];
        Shuffle(shuffledPool, rng);

        var chosen = shuffledPool.Take(TotalPairs).ToArray();
        var cards = new List<CatalogIcon>(TotalCards);
        foreach (CatalogIcon icon in chosen)
        {
            cards.Add(icon);
            cards.Add(icon);
        }
        Shuffle(cards, rng);

        IconIds = cards.Select(c => c.Id).ToArray();
        IconNames = cards.Select(c => c.Name).ToArray();
        Matched = new bool[TotalCards];
    }

    public MemoryGame(SavedMemoryGame saved)
    {
        Size = saved.Size;
        Deck = saved.Deck;
        var spec = MemoryInfo.Spec(saved.Size);
        Cols = spec.Cols;
        Rows = spec.Rows;
        TotalPairs = spec.Pairs;

        IconIds = saved.IconIds.Length == TotalCards ? [.. saved.IconIds] : new string[TotalCards];
        IconNames = IconIds.Select(id => IconCatalog.Find(id)?.Name ?? id).ToArray();
        Matched = saved.Matched.Length == TotalCards ? [.. saved.Matched] : new bool[TotalCards];
        MatchedPairs = Matched.Count(m => m) / 2;
        Moves = Math.Max(0, saved.Moves);
        ElapsedSeconds = Math.Max(0, saved.ElapsedSeconds);
        BestStreak = Math.Max(0, saved.BestStreak);
        HintsUsed = Math.Max(0, saved.HintsUsed);
    }

    public SavedMemoryGame ToSaved() => new()
    {
        Size = Size,
        Deck = Deck,
        IconIds = [.. IconIds],
        Matched = [.. Matched],
        Moves = Moves,
        ElapsedSeconds = ElapsedSeconds,
        BestStreak = BestStreak,
        HintsUsed = HintsUsed
    };

    public bool IsFaceUp(int index) => index >= 0 && index < TotalCards && (Matched[index] || index == FirstOpen || index == SecondOpen);

    public (int A, int B) ClearMismatch()
    {
        if (!PendingMismatch) return (-1, -1);
        int a = FirstOpen, b = SecondOpen;
        FirstOpen = -1;
        SecondOpen = -1;
        return (a, b);
    }

    public (FlipOutcome Outcome, int ClosedA, int ClosedB, int MatchedA, int MatchedB) FlipCard(int index)
    {
        if (Paused || Completed || index < 0 || index >= TotalCards || Matched[index])
            return (FlipOutcome.Ignored, -1, -1, -1, -1);

        int closedA = -1, closedB = -1;
        if (PendingMismatch)
        {
            // Immediately resolve previous mismatch so rapid players never feel blocked
            if (index == FirstOpen || index == SecondOpen)
            {
                (closedA, closedB) = ClearMismatch();
                return (FlipOutcome.Ignored, closedA, closedB, -1, -1);
            }
            (closedA, closedB) = ClearMismatch();
        }

        if (index == FirstOpen)
            return (FlipOutcome.Ignored, closedA, closedB, -1, -1);

        if (FirstOpen < 0)
        {
            FirstOpen = index;
            return (FlipOutcome.FirstCard, closedA, closedB, -1, -1);
        }

        SecondOpen = index;
        Moves++;
        if (IconIds[FirstOpen] == IconIds[SecondOpen])
        {
            int a = FirstOpen, b = SecondOpen;
            Matched[a] = true;
            Matched[b] = true;
            MatchedPairs++;
            CurrentStreak++;
            if (CurrentStreak > BestStreak) BestStreak = CurrentStreak;
            FirstOpen = -1;
            SecondOpen = -1;
            return (FlipOutcome.Match, closedA, closedB, a, b);
        }

        CurrentStreak = 0;
        return (FlipOutcome.Mismatch, closedA, closedB, -1, -1);
    }

    /// <summary>Returns a pair of unmatched card indices to briefly reveal as a hint.</summary>
    public (int A, int B) FindHintPair()
    {
        if (Paused || Completed) return (-1, -1);
        if (FirstOpen >= 0 && !PendingMismatch)
        {
            string id = IconIds[FirstOpen];
            for (int i = 0; i < TotalCards; i++)
                if (i != FirstOpen && !Matched[i] && IconIds[i] == id)
                {
                    HintsUsed++;
                    return (FirstOpen, i);
                }
        }
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < TotalCards; i++)
        {
            if (Matched[i]) continue;
            if (seen.TryGetValue(IconIds[i], out int first))
            {
                HintsUsed++;
                return (first, i);
            }
            seen[IconIds[i]] = i;
        }
        return (-1, -1);
    }

    internal static CatalogIcon[] SelectPool(MemoryDeck deck)
    {
        var distinct = IconCatalog.All
            .Where(i => !i.Id.StartsWith("mark-progress-", StringComparison.Ordinal)
                && !i.Id.StartsWith("mark-priority-", StringComparison.Ordinal))
            .ToArray();
        CatalogIcon[] filtered = deck switch
        {
            MemoryDeck.Cooking => distinct.Where(i => i.Group == "Vaření a potraviny").ToArray(),
            MemoryDeck.Technology => distinct.Where(i => i.Group is "Technologie" or "Nástroje").ToArray(),
            MemoryDeck.Ideas => distinct.Where(i => i.Group is "Myšlenky" or "Značky" or "Priority" or "Plánování").ToArray(),
            _ => distinct
        };
        return filtered.Length >= 18 ? filtered : distinct;
    }

    private static void Shuffle<T>(IList<T> list, Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
