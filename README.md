# AVATranscribe (آوا)

AVATranscribe turns spoken Persian into editable text on Android. Dictate a note from the microphone or open an existing recording. Speech recognition runs on the device using the bundled Persian TinyASR model, so you can transcribe in airplane mode without an account, API key, or first-run model download.

The app uses **C# and .NET MAUI** for its right-to-left interface, **Android audio APIs** for capture and decoding, and **WebAssembly** for speech recognition.

<p align="center">
  <img src="docs/images/ava-transcribe.webp" width="320" alt="AVATranscribe on Android in light mode, showing the Persian speech waveform, recording controls, and an editable two-word transcript" />
</p>

## Using Ava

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
git clone https://github.com/MostafaJafari1/AvaTranscribe.git
cd AvaTranscribe
dotnet workload restore AVATranscribe.csproj
dotnet build AVATranscribe.csproj -f net11.0-android -c Debug
```

To run from Visual Studio, open [AVATranscribe.slnx](AVATranscribe.slnx), select an Android target, and press **F5**. To deploy from the command line with a device connected or an emulator running, use:

```sh
dotnet build AVATranscribe.csproj -f net11.0-android -c Debug -t:Run
```

The first build may need internet access to restore dependencies. The installed app reads the recognition assets from its own package.

## How transcription works

1. **Load the model early.** When the main page is visible and attached to its window, it schedules model initialization. If you tap Start while loading is in progress, the app waits for the same task. Switching apps keeps the model alive while the Android process survives.
2. **Prepare the audio.** For live speech, Android's `AudioRecord` captures 16 kHz, 16-bit mono PCM. For imported files, Android's media codecs decode the audio, then Ava mixes the channels down to mono and resamples to 16 kHz.
3. **Run recognition locally.** A bounded C# channel buffers audio between capture and recognition. An embedded Android WebView hosts a Web Worker that reconstructs the Persian model, decompresses the voice activity detector, and runs TinyASR through WebAssembly. The visible controls are native MAUI views.
4. **Update the editor.** The worker returns provisional and committed words. Ava updates the live text as recognition progresses and saves the draft locally when the session ends.

### Bundled assets

The [project file](AVATranscribe.csproj) packages the following files from [Resources/Raw/Asr](Resources/Raw/Asr). Keep their names and order intact.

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
