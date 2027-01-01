namespace AVATranslate;

internal static class SpeechChunks
{
    public static IEnumerable<string> Split(string text, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 2);
        int start = 0;
        while (start < text.Length)
        {
            int end = Math.Min(text.Length, start + limit);
            if (end < text.Length)
            {
                int boundary = text.LastIndexOfAny(['.', '!', '?', '\n'], end - 1, limit);
                if (boundary < start + limit / 2)
                    boundary = text.LastIndexOf(' ', end - 1, limit);
                if (boundary >= start) end = boundary + 1;
                if (char.IsHighSurrogate(text[end - 1])) end--;
            }
            string part = text[start..end].Trim();
            if (part.Length > 0) yield return part;
            start = end;
        }
    }
}
