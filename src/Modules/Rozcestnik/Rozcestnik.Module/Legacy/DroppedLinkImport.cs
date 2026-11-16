namespace Rozcestnik;

internal sealed record DroppedLinkCandidate(
    string Name,
    string Path,
    ItemIconType IconType)
{
    public LinkItem CreateLinkItem(string groupId, string colorId)
    {
        return LinkItem.Create(
            Name,
            Path,
            groupId,
            IconType,
            colorId);
    }
}

internal static class DroppedLinkImport
{
    public static IReadOnlyList<DroppedLinkCandidate> CreateCandidates(
        IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var candidates = new List<DroppedLinkCandidate>();
        var seenPaths = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        foreach (string path in paths)
        {
            if (!TryNormalizePath(path, out string normalizedPath) ||
                !seenPaths.Add(normalizedPath))
            {
                continue;
            }

            bool isFolder = Directory.Exists(normalizedPath);
            bool isFile = !isFolder && File.Exists(normalizedPath);

            if (!isFolder && !isFile)
            {
                continue;
            }

            string name = isFolder
                ? new DirectoryInfo(normalizedPath).Name
                : System.IO.Path.GetFileNameWithoutExtension(
                    normalizedPath);

            if (string.IsNullOrWhiteSpace(name))
            {
                name = System.IO.Path.GetFileName(normalizedPath);
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                name = normalizedPath;
            }

            candidates.Add(new DroppedLinkCandidate(
                name,
                normalizedPath,
                isFolder
                    ? ItemIconType.Folder
                    : ItemIconType.File));
        }

        return candidates;
    }

    public static bool TryNormalizePath(
        string? path,
        out string normalizedPath)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            normalizedPath = string.Empty;
            return false;
        }

        try
        {
            normalizedPath = System.IO.Path.TrimEndingDirectorySeparator(
                System.IO.Path.GetFullPath(path.Trim()));
            return true;
        }
        catch (Exception exception) when (
            exception is ArgumentException or
            NotSupportedException or
            PathTooLongException)
        {
            normalizedPath = string.Empty;
            return false;
        }
    }
}
