using System.Globalization;

namespace AVATranslate;

public partial class MainPage
{
    const string VoiceKey = "ava.tts.voice", RateKey = "ava.tts.rate", AutoKey = "ava.tts.auto";
    static readonly float[] Rates = [0.75f, 0.9f, 1f, 1.15f, 1.3f];
    AmericanSpeaker? speaker;
    CancellationTokenSource? speechSession;
    bool pendingSpeech;
    int speedIndex;

    void ConfigureSpeech()
    {
        speedIndex = Math.Clamp(Preferences.Default.Get(RateKey, 2), 0, Rates.Length - 1);
        Speed.Text = SpeedLabel(Rates[speedIndex]);
        AutoSpeak.IsToggled = Preferences.Default.Get(AutoKey, false);
        AutoSpeak.Toggled += (_, e) =>
        {
            Preferences.Default.Set(AutoKey, e.Value);
            if (!e.Value) StopPlayback();
        };
    }

    static string SpeedLabel(float rate) => rate.ToString("0.##", CultureInfo.InvariantCulture) + "×";

    void RefreshPlayback()
    {
        Listen.IsEnabled = !starting && active == null && !string.IsNullOrWhiteSpace(English.Text);
        if (!Listen.IsEnabled || !pendingSpeech) return;
        pendingSpeech = false;
        if (AutoSpeak.IsToggled && visible && !sleeping) _ = PlayAsync();
    }

    void OnListen(object? sender, EventArgs e)
    {
        if (speechSession != null) StopPlayback();
        else _ = PlayAsync();
    }

    void StopPlayback()
    {
        pendingSpeech = false;
        if (speechSession == null) return;
        var previous = speechSession;
        speechSession = null;
        previous.Cancel();
        Listen.Text = "🔊 پخش";
        try { speaker?.Stop(); }
        catch (Exception ex) { Report("stop speech", ex); }
    }

    async void OnSpeed(object? sender, EventArgs e)
    {
        var labels = Rates.Select(SpeedLabel).ToArray();
        var chosen = await DisplayActionSheetAsync("سرعت تلفظ", "انصراف", null, labels);
        int index = Array.IndexOf(labels, chosen);
        if (index < 0 || disposed) return;
        StopPlayback();
        speedIndex = index;
        Speed.Text = labels[index];
        Preferences.Default.Set(RateKey, index);
    }

    async void OnChooseVoice(object? sender, EventArgs e)
    {
        StopPlayback();
        await PlayAsync(chooseVoice: true);
    }

    async Task PlayAsync(bool chooseVoice = false)
    {
        if (disposed || sleeping || starting || active != null || speechSession != null) return;
        string text = English.Text?.Trim() ?? "";
        if (!chooseVoice && text.Length == 0) return;
        using var session = new CancellationTokenSource();
        speechSession = session;
        var token = session.Token;
        Listen.Text = "■ توقف";
        TranslationStatus.Text = "";
        try
        {
            speaker ??= new AmericanSpeaker();
            var voices = await speaker.VoicesAsync(token);
            token.ThrowIfCancellationRequested();
            if (voices.Length == 0)
            {
                TranslationStatus.Text = "در تنظیمات تبدیل متن به گفتار گوشی، صدای آفلاین انگلیسی آمریکا را نصب کن.";
                speaker.Dispose();
                speaker = null;
                return;
            }
            string saved = Preferences.Default.Get(VoiceKey, "");
            var voice = voices.FirstOrDefault(v => v.Name == saved) ?? voices[0];
            if (chooseVoice)
            {
                var labels = voices.Select((v, i) => $"{i + 1} · {v.Name}" + (v.Name == voice.Name ? " ✓" : "")).ToArray();
                var selected = await DisplayActionSheetAsync("انتخاب صدای آمریکایی", "انصراف", null, labels);
                token.ThrowIfCancellationRequested();
                int index = Array.IndexOf(labels, selected);
                if (index < 0) return;
                voice = voices[index];
                Preferences.Default.Set(VoiceKey, voice.Name!);
                if (text.Length == 0) text = "Hello! This is Ava. How are you today?";
            }
            await speaker.SpeakAsync(text, voice, Rates[speedIndex], token);
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Report("speech", ex);
            TranslationStatus.Text = "پخش نشد. موتور گفتار و صدای آفلاین انگلیسی آمریکا را بررسی کن.";
            speaker?.Dispose();
            speaker = null;
        }
        finally
        {
            if (speechSession == session)
            {
                speechSession = null;
                Listen.Text = "🔊 پخش";
            }
        }
    }
}
