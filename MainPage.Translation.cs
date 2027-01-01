using Android.Gms.Extensions;
using Xamarin.Google.MLKit.NL.Translate;

namespace AVATranslate;

public partial class MainPage
{
    ITranslator? translator;
    bool translating, modelAvailable;
    int translationRevision;

    void OnRetry(object? sender, EventArgs e) => RequestTranslation();

    // All state lives on the UI thread. One pump owns the client and coalesces
    // partial transcripts while the model downloads or a translation is running.
    void RequestTranslation()
    {
        translationRevision++;
        English.Text = "";
        ShareEnglish.IsEnabled = CopyEnglish.IsEnabled = false;
        if (Retry.IsVisible && !string.IsNullOrWhiteSpace(Note.Text))
            Retry.IsVisible = false;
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
                TranslationStatus.Text = "آماده‌سازی مترجم… بار اول اینترنت لازم است.";
                using var builder = new TranslatorOptions.Builder();
                builder.SetSourceLanguage("fa");
                builder.SetTargetLanguage("en");
                using var options = builder.Build();
                translator ??= Translation.GetClient(options);
                await translator.DownloadModelIfNeeded().AsAsync();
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
                    using var translated = await translator!.Translate(part).AsAsync<Java.Lang.String>();
                    if (disposed) return;
                    if (revision != translationRevision) break;
                    results.Add(translated.ToString());
                }
                if (revision != translationRevision) continue;
                English.Text = string.Join("\n", results);
                ShareEnglish.IsEnabled = CopyEnglish.IsEnabled = !string.IsNullOrWhiteSpace(English.Text);
                TranslationStatus.Text = "";
                return;
            }
        }
        catch (Exception ex)
        {
            if (disposed) return;
            Report("translation", ex);
            TranslationStatus.Text = modelAvailable
                ? "ترجمه انجام نشد. دوباره تلاش کن."
                : "دانلود مدل انجام نشد. اتصال اینترنت را بررسی کن.";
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
            while (line.Length - start > 450)
            {
                int end = line.LastIndexOfAny(['.', '؟', '!', ' '], start + 449, 450) + 1;
                if (end <= start) end = start + 450;
                if (char.IsHighSurrogate(line[end - 1])) end--;
                yield return line[start..end].Trim();
                start = end;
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
        translator?.Close();
        translator?.Dispose();
        translator = null;
    }
}
