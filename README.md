# AVATranslate

AVATranslate is a .NET MAUI project for offline Persian–English voice translation on Android. The goal is to let two people take turns speaking, read the translation, and hear it in the other language.

**Current status:** This build transcribes Persian speech into editable Persian text. English speech recognition, translation, and spoken playback are still planned.

## What works today

The app builds on [AVATranscribe](https://github.com/MostafaJafari1/AvaTranscribe). It includes the Persian TinyASR model and runs speech recognition on the device without an account, API key, or first-run download.

<p align="center">
  <img src="docs/images/ava-transcribe.webp" width="320" alt="Persian dictation screen showing a waveform, recording controls, and a two-word transcript" />
  <br />
  <em>Current Persian transcription screen</em>
</p>

## Translation roadmap

- [x] Capture Persian speech from the microphone or import a recording.
- [x] Display and edit the transcript on the device.
- [ ] Add the English TinyASR model and a control to switch speaking languages.
- [ ] Integrate Google ML Kit for Persian-to-English and English-to-Persian text translation.
- [ ] Show the original transcript and its translation together.
- [ ] Add spoken playback using an available offline voice for the target language.
- [ ] Verify both directions in airplane mode after the required language resources are installed.

## Try Persian transcription

Ava starts loading the model when the main screen opens. Loading the model does not activate the microphone.

| Task | What to do |
| --- | --- |
| Dictate a note | Tap **شروع گفتار** and grant microphone access. Watch the waveform, timer, and live transcript. Recent words may change as you continue speaking. |
| Keep recording in the background | Start recording while Ava is open, then switch apps. Stop from Ava or the recording notification. Removing Ava from recent apps ends capture. |
| Transcribe a recording | Tap **تبدیل صدای تماس از فایل** and choose a file with the Android document picker. Ava can transcribe a previously recorded call. It does not record phone calls. |
| Review text | Switch between **متن گفتار** for dictation and **آخرین تماس** for the latest imported transcript. Edit the text and check the word count. |
| Save or share | Copy the text, save a UTF-8 `.txt` file, or send the text to WhatsApp or an SMS app. |

Ava keeps the dictation draft and the latest imported transcript separately in local preferences. Save a copy before replacing an imported transcript you want to keep. The app also remembers your light or dark theme.

## Build and run

You will need the .NET 11 SDK, the .NET MAUI Android workload, a compatible Android SDK and JDK, and an Android device or emulator with an up-to-date Android System WebView.

```sh
git clone https://github.com/MostafaJafari1/AVATranslate.git
cd AVATranslate
dotnet workload restore AVATranslate.csproj
dotnet build AVATranslate.csproj -f net11.0-android -c Debug
```

To run from Visual Studio, open [AVATranslate.slnx](AVATranslate.slnx), select an Android target, and press **F5**. To deploy from the command line with a device connected or an emulator running, use:

```sh
dotnet build AVATranslate.csproj -f net11.0-android -c Debug -t:Run
```

The Android application ID is `com.mostafajafari.avatranslate`, so the translator has its own installation and local drafts.

The first build may need internet access to restore dependencies. The installed app reads the recognition assets from its own package.

## How the current speech recognizer works

1. **Load the model early.** When the main page is visible and attached to its window, it schedules model initialization. If you tap Start while loading is in progress, the app waits for the same task. Switching apps keeps the model alive while the Android process survives.
2. **Prepare the audio.** For live speech, Android's `AudioRecord` captures 16 kHz, 16-bit mono PCM. For imported files, Android's media codecs decode the audio, then Ava mixes the channels down to mono and resamples to 16 kHz.
3. **Run recognition locally.** A bounded C# channel buffers audio between capture and recognition. An embedded Android WebView hosts a Web Worker that reconstructs the Persian model, decompresses the voice activity detector, and runs TinyASR through WebAssembly. The visible controls are native MAUI views.
4. **Update the editor.** The worker returns provisional and committed words. Ava updates the live text as recognition progresses and saves the draft locally when the session ends.

### Bundled assets

The [project file](AVATranslate.csproj) packages the following files from [Resources/Raw/Asr](Resources/Raw/Asr). Keep their names and order intact.

| Asset | Purpose |
| --- | --- |
| `engine.bin` | TinyASR WebAssembly engine |
| `vad.bin` | Compressed Silero voice activity detector |
| `fa-00.bin` through `fa-03.bin` | Four consecutive parts of one compressed Persian model. The worker joins them before decompression. |

### Where to look in the code

| File | Responsibilities |
| --- | --- |
| [MainPage.xaml](MainPage.xaml) | Persian layout, recording controls, waveform, editor, and sharing actions |
| [MainPage.xaml.cs](MainPage.xaml.cs) | Model warm-up, microphone input, file decoding, embedded worker, transcript updates, and draft storage |
| [MainActivity.cs](Platforms/Android/MainActivity.cs) | Android document picker, foreground microphone service, and recording notification |

## Privacy and limitations

- The recognition WebView blocks network loads. Audio is processed locally. Sharing a transcript passes the transcript to another app.
- Microphone access is needed for live dictation. Allow notifications to see the background recording controls on Android versions that request permission.
- The current build recognizes Persian speech. It does not translate text or synthesize speech.
- File compatibility depends on the codecs available on the device. If a recording fails to open, try a 16 kHz mono PCM WAV file.

## Quick offline check

Enable airplane mode, launch Ava, and wait for the Persian model to load. Dictate a short sentence, switch apps, and stop recording from the notification. Return to Ava and verify that the text is editable. Import a recording and switch back to the dictation draft to confirm that the two transcripts remain separate.

## Acknowledgments

- [Telegram TinyASR](https://huggingface.co/TelegramMessenger/TinyASR) provides the Persian speech recognition model.
- [TinyASR by dkaraush](https://github.com/dkaraush/tinyasr) provides the speech recognition engine and WebAssembly implementation.
- [Silero VAD](https://github.com/snakers4/silero-vad) detects speech in the audio stream.
