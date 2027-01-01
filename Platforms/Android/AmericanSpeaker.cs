using Android.Speech.Tts;
using Tts = Android.Speech.Tts.TextToSpeech;
using AndroidVoice = Android.Speech.Tts.Voice;

namespace AVATranslate;

// Calls into the engine are serialized on the UI thread. Android may invoke
// progress listeners on binder threads, so they only complete tasks.
internal sealed class AmericanSpeaker : IDisposable
{
    sealed class Listener : UtteranceProgressListener, Tts.IOnInitListener
    {
        internal readonly TaskCompletionSource<bool> Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource<bool>> Pending = new();
        public void OnInit(OperationResult status) => Ready.TrySetResult(status == OperationResult.Success);
        public override void OnStart(string? id) { }
        public override void OnDone(string? id) => Complete(id, true);
        public override void OnError(string? id) => Complete(id, false);
        public override void OnError(string? id, TextToSpeechError error) => Complete(id, false);
        public override void OnStop(string? id, bool interrupted) => Complete(id, false);
        void Complete(string? id, bool ok)
        {
            if (id != null && Pending.TryRemove(id, out var item)) item.TrySetResult(ok);
        }
    }

    readonly Listener listener = new();
    readonly Tts tts;
    bool closed;

    public AmericanSpeaker()
    {
        tts = new Tts(Android.App.Application.Context, listener);
    }

    public async Task<AndroidVoice[]> VoicesAsync(CancellationToken token)
    {
        if (!await listener.Ready.Task.WaitAsync(TimeSpan.FromSeconds(10), token))
            throw new InvalidOperationException("TTS initialization failed");
        token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(closed, this);
        tts.SetOnUtteranceProgressListener(listener);
        return (tts.Voices ?? Array.Empty<AndroidVoice>())
            .Where(v => v.Locale?.Language == "en" && v.Locale.Country == "US" &&
                !v.IsNetworkConnectionRequired &&
                v.Features?.Contains(Tts.Engine.KeyFeatureNotInstalled!) != true &&
                !string.IsNullOrEmpty(v.Name))
            .OrderByDescending(v => v.Quality).ThenBy(v => v.Latency).ThenBy(v => v.Name)
            .ToArray();
    }

    public async Task SpeakAsync(string text, AndroidVoice voice, float rate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if ((int)tts.SetVoice(voice) != 0 || (int)tts.SetSpeechRate(rate) != 0)
            throw new InvalidOperationException("TTS voice unavailable");
        foreach (var piece in SpeechChunks.Split(text, Math.Min(Tts.MaxSpeechInputLength, 1800)))
        {
            token.ThrowIfCancellationRequested();
            string id = Guid.NewGuid().ToString("N");
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            listener.Pending[id] = done;
            try
            {
                if ((int)tts.Speak(piece, QueueMode.Flush, null, id) != 0 ||
                    !await done.Task.WaitAsync(TimeSpan.FromMinutes(6), token))
                    throw new InvalidOperationException("TTS playback failed");
            }
            finally { listener.Pending.TryRemove(id, out _); }
        }
    }

    public void Stop()
    {
        if (!closed && listener.Ready.Task.IsCompletedSuccessfully && listener.Ready.Task.Result)
            tts.Stop();
    }

    public void Dispose()
    {
        if (closed) return;
        closed = true;
        listener.Ready.TrySetCanceled();
        tts.Shutdown();
        tts.Dispose();
    }
}
