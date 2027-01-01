<img src="Resources/AppIcon/appicon.png" width="92" alt="Ava Translator icon" />

# AVATranslate · مترجم آوا

A Persian-to-English translator for Android built with .NET MAUI. Speak Persian or type into the upper editor. The English translation appears in the lower panel. Both panels scroll independently, so you can review the original and the translation together.

## First use

1. Open **مترجم آوا**. Both models are bundled, so even the first launch works offline. Allow about 212 MB of extra free space for the translation files extracted on first use. If setup fails, free up space and tap **تلاش دوباره**.
2. Type or paste a Persian sentence, or tap **شروع گفتار** and grant microphone access. The compact recording bar shows the waveform and elapsed time. Tap **توقف** to finish.
3. Edit the Persian text to correct recognition errors. The English result refreshes automatically after a short pause. Copy either text or use **اشتراک** to share the English result through Android.
4. After the translation model is ready, try a different sentence in airplane mode. The Persian speech model is already packaged with the app.

## Listen to the translation

Tap **🔊 پخش** beside the English result to listen, then **توقف** to stop. Tap **صدای آمریکا** to choose an installed US English voice and hear a preview. With no translation on screen, Ava reads a sample greeting. Tap **1×** to choose a speed from 0.75× to 1.3×.

**پخش خودکار** is off by default. When enabled, it reads new translations after a pause in typing or after dictation finishes. Starting the microphone, editing the source or leaving the app stops playback. Voice, speed and autoplay settings persist between launches.

[Android speech playback](Platforms/Android/AmericanSpeaker.cs) uses the device's default text-to-speech engine. Ava selects only en-US voices marked as offline and installed by that engine. No extra speech model is bundled. If no voice is available, install English (United States) voice data in Android's text-to-speech settings and retry. Persian transcription and translation continue to work without a voice.

English dictation and reverse translation are outside this build.

## How it works

- [MainPage.xaml](MainPage.xaml) lays out the recording bar, right-to-left source editor, left-to-right result and theme switch.
- [MainPage.xaml.cs](MainPage.xaml.cs) captures 16 kHz mono PCM and streams it to the bundled [TinyASR](https://github.com/dkaraush/tinyasr) WebAssembly worker. The [Persian model](https://huggingface.co/TelegramMessenger/TinyASR) and [Silero VAD](https://github.com/snakers4/silero-vad) load from [Resources/Raw/Asr](Resources/Raw/Asr).
- [MainPage.Translation.cs](MainPage.Translation.cs) waits for a pause in typing or dictation, splits long text at sentence boundaries where possible, and discards results for outdated text.
- [QuickMtEngine.cs](QuickMT/QuickMtEngine.cs) extracts the bundled files into private, versioned storage outside Android backup. It calls [the C++ bridge](QuickMT/Native/bridge.cpp) on a worker thread. SentencePiece encodes Persian text, CTranslate2 runs the INT8 model with beam size 3, and a separate English tokenizer decodes the result.
- [MainActivity.cs](Platforms/Android/MainActivity.cs) hosts the microphone foreground service. Recording starts only when requested and can continue while another app is open. Allow notifications to access the stop action.

The Persian draft and theme are saved in local preferences. Sharing sends text to the app you select. Translation quality depends on the source text. Check names, numbers and important details before sharing.

## QuickMT model and runtime

This build replaces ML Kit with [QuickMT Persian → English](https://huggingface.co/quickmt/quickmt-fa-en), using the [INT8 conversion by value-productions](https://huggingface.co/value-productions/quickmt-fa-en-int8) under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). See [third-party notices](Resources/Raw/QuickMtNotices.txt).

The [build target](QuickMT/QuickMT.targets) downloads six files from a pinned Hugging Face revision into `obj/quickmt` and verifies their SHA-256 hashes before packaging. The weights live upstream. A clean build needs internet access. For offline builds, prepopulate that folder with the six exact files and restore the NuGet packages in advance. If a download was interrupted and verification fails, delete the affected file and rebuild.

The repository includes [the arm64-v8a runtime](QuickMT/arm64-v8a/libavaquickmt.so). The Android NDK is only needed to rebuild this library. To reproduce it on Linux with NDK r28c, CMake, Ninja, Bash, curl and tar, set `ANDROID_NDK_HOME` to the NDK root and run from the project root:

```sh
work=$(mktemp -d)
cp QuickMT/Native/* "$work/"
(cd "$work" && bash deps.sh && bash build.sh)
cp "$work/out/libavaquickmt.so" QuickMT/arm64-v8a/
```

## Build for Android

Install the .NET 11 SDK, MAUI Android workload, a compatible JDK and Android SDK. Use a device with a recent Android System WebView.

```sh
git clone https://github.com/MostafaJafari1/AVATranslate.git
cd AVATranslate
dotnet workload restore AVATranslate.csproj
dotnet build AVATranslate.csproj -f net11.0-android -c Debug -t:Run
```

Alternatively, open [AVATranslate.slnx](AVATranslate.slnx) in Visual Studio and select an Android device. The application ID is `com.mostafajafari.avatranslate`.

### Publish an ARM64 APK

```sh
dotnet publish AVATranslate.csproj -f net11.0-android -c Release -r android-arm64 -p:AndroidPackageFormats=apk -p:PublishReadyToRun=false
```

The publish target also copies the signed package to **مترجم آوا.apk** in the publish directory. Use your own persistent signing key for distribution and updates.

## Device checks

- Launch in airplane mode, enter a Persian sentence, and verify that an English translation appears. Restart and try another sentence offline.
- Type a sentence and immediately replace it with a different one. Only the latest translation should remain.
- Clear the draft during translation and confirm that the result stays empty.
- Dictate a sentence, stop from the notification, edit the transcript and copy the English result.
- Switch themes, restart and verify that the draft and theme are restored.

- In airplane mode, test voice selection, speed changes, stopping a long translation and starting the microphone during playback.
- With autoplay enabled, confirm that interim speech transcripts stay silent and that restarting with a saved draft does not read it aloud.
