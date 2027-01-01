<img src="Resources/AppIcon/appicon.png" width="92" alt="Ava Translator icon" />

# AVATranslate · مترجم آوا

A Persian-to-English translator for Android built with .NET MAUI. Speak Persian or type into the upper editor. The English translation appears in the lower panel. Both panels scroll independently, so you can review the original and the translation together.

## First use

1. Open **مترجم آوا** with an internet connection. Google ML Kit downloads its translation model if it is missing. If the download fails, reconnect and tap **تلاش دوباره**.
2. Type or paste a Persian sentence, or tap **شروع گفتار** and grant microphone access. The compact recording bar shows the waveform and elapsed time. Tap **توقف** to finish.
3. Edit the Persian text to correct recognition errors. The English result refreshes automatically after a short pause. Copy either text or use **اشتراک** to share the English result through Android.
4. After the translation model is ready, try a different sentence in airplane mode. The Persian speech model is already packaged with the app.

Only Persian-to-English translation is implemented. English dictation, reverse translation and synthesized speech are outside this build.

## How it works

- [MainPage.xaml](MainPage.xaml) lays out the recording bar, right-to-left source editor, left-to-right result and theme switch.
- [MainPage.xaml.cs](MainPage.xaml.cs) captures 16 kHz mono PCM and streams it to the bundled [TinyASR](https://github.com/dkaraush/tinyasr) WebAssembly worker. The [Persian model](https://huggingface.co/TelegramMessenger/TinyASR) and [Silero VAD](https://github.com/snakers4/silero-vad) load from [Resources/Raw/Asr](Resources/Raw/Asr).
- [MainPage.Translation.cs](MainPage.Translation.cs) uses [Google ML Kit on-device translation](https://developers.google.com/ml-kit/language/translation/android) through the Xamarin.Google.MLKit.Translate bindings. A single client handles model preparation and translation. A revision counter discards results for outdated text.
- [MainActivity.cs](Platforms/Android/MainActivity.cs) hosts the microphone foreground service. Recording starts only when requested and can continue while another app is open. Allow notifications to access the stop action.

The Persian draft and theme are saved in local preferences. Sharing sends text to the app you select. Translation quality depends on the source text. Check names, numbers and important details before sharing.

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

- On first launch, test the download with the network disabled, then reconnect and retry.
- Type a sentence and immediately replace it with a different one. Only the latest translation should remain.
- Clear the draft during translation and confirm that the result stays empty.
- Dictate a sentence, stop from the notification, edit the transcript and copy the English result.
- Switch themes, restart and verify that the draft and theme are restored.
