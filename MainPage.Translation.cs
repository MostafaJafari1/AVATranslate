namespace AVATranslate;

public partial class MainPage
{
    QuickMtEngine? translator;
    bool translating, modelAvailable;
    int translationRevision;

    void OnRetry(object? sender, EventArgs e) { Retry.IsVisible = false; RequestTranslation(); }

    // All state lives on the UI thread. One pump owns the client and coalesces
    // partial transcripts while the model loads or a translation is running.
    void RequestTranslation()
    {
        translationRevision++;
        English.Text = "";
        ShareEnglish.IsEnabled = CopyEnglish.IsEnabled = false;
        if (Retry.IsVisible && !modelAvailable) return;
        if (!translating) _ = TranslateLatestAsync();
    }

    async Task TranslateLatestAsync()
    {
        translating = true;
        Retry.IsVisible = false;
        try
        {
            if (!modelAvailable)
            {
                TranslationStatus.Text = "آماده‌سازی مترجم آفلاین…";
                translator = await Task.Run(QuickMtEngine.LoadAsync);
                modelAvailable = true;
            }

            while (!disposed)
            {
                int revision = translationRevision;
                string source = Note.Text?.Trim() ?? "";
                if (source.Length == 0)
                {
                    TranslationStatus.Text = "مترجم آفلاین آماده است";
                    return;
                }
                TranslationStatus.Text = "در حال ترجمه…";
                await Task.Delay(active == null ? 380 : 600);
                if (disposed) return;
                if (revision != translationRevision) continue;

                var results = new List<string>();
                foreach (string part in SplitText(source))
                {
                    var translated = await Task.Run(() => translator!.Translate(part));
                    if (disposed) return;
                    if (revision != translationRevision) break;
                    results.Add(translated);
                }
                if (revision != translationRevision) continue;
                English.Text = string.Join("\n", results);
                ShareEnglish.IsEnabled = CopyEnglish.IsEnabled = !string.IsNullOrWhiteSpace(English.Text);
                TranslationStatus.Text = "";
                RefreshPlayback();
                return;
            }
        }
        catch (Exception ex)
        {
            if (disposed) return;
            Report("translation", ex);
            TranslationStatus.Text = modelAvailable
                ? "ترجمه انجام نشد. دوباره تلاش کن."
                : "مدل باز نشد. فضای خالی دستگاه را بررسی کن.";
            Retry.IsVisible = true;
        }
        finally
        {
            translating = false;
            if (disposed) CloseTranslator();
        }
    }

    static IEnumerable<string> SplitText(string source)
    {
        foreach (var line in source.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int start = 0;
            const int limit = 320;
            while (line.Length - start > limit)
            {
                int end = line.LastIndexOfAny(['.', '؟', '!', '?', '؛'], start + limit - 1, limit) + 1;
                if (end <= start) end = line.LastIndexOf(' ', start + limit - 1, limit) + 1;
                if (end <= start) end = start + limit;
                if (char.IsHighSurrogate(line[end - 1])) end--;
                yield return line[start..end].Trim();
                start = end;
                while (start < line.Length && char.IsWhiteSpace(line[start])) start++;
            }
            if (start < line.Length) yield return line[start..];
        }
    }

    void StopTranslation()
    {
        translationRevision++;
        if (!translating) CloseTranslator();
    }

    void CloseTranslator()
    {
        translator?.Dispose();
        translator = null;
    }
}
