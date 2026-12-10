namespace FocusApp.Core.Policy;

public static class PublisherName
{
    public static string? Simplify(string? subjectOrName)
    {
        if (string.IsNullOrWhiteSpace(subjectOrName))
        {
            return null;
        }

        var text = subjectOrName.Trim().Trim('"');
        foreach (var part in text.Split(',', ';'))
        {
            var piece = part.Trim();
            if (piece.StartsWith("CN=", StringComparison.OrdinalIgnoreCase) && piece.Length > 3)
            {
                return piece[3..].Trim();
            }
        }

        return text;
    }

    public static bool Same(string? left, string? right)
    {
        var a = Simplify(left);
        var b = Simplify(right);
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
        {
            return false;
        }

        return a.Equals(b, StringComparison.OrdinalIgnoreCase)
            || a.Contains(b, StringComparison.OrdinalIgnoreCase)
            || b.Contains(a, StringComparison.OrdinalIgnoreCase);
    }
}

public static class HashText
{
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var hex = value.Trim().Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();
        if (hex.Length != 64)
        {
            return null;
        }

        foreach (var ch in hex)
        {
            var digit = ch is >= '0' and <= '9' || ch is >= 'a' and <= 'f';
            if (!digit)
            {
                return null;
            }
        }

        return hex;
    }
}
