namespace RuleCraft.Core;

internal static class TableCell
{
    public static bool IsWildcard(string? cell)
    {
        if (string.IsNullOrWhiteSpace(cell))
        {
            return true;
        }

        return cell.Trim() == "-";
    }

    private static readonly string[] Comparators = { "==", "!=", ">=", "<=", ">", "<" };

    public static bool TryParseComparator(string? cell, out string op, out string rhs)
    {
        op = string.Empty;
        rhs = string.Empty;
        if (cell is null)
        {
            return false;
        }

        var text = cell.TrimStart();
        foreach (var candidate in Comparators)
        {
            if (text.StartsWith(candidate, StringComparison.Ordinal))
            {
                op = candidate;
                rhs = text[candidate.Length..].Trim();
                return true;
            }
        }

        return false;
    }
}
