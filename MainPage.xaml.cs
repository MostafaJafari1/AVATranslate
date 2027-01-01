using System.Text.Json;
using System.Threading.Channels;
using Browser = Android.Webkit.WebView;
using Media = Android.Media;

namespace AVATranscribe;

public partial class MainPage : ContentPage
{
    const string Key = "ava.draft.v1";
    Browser? runtime;
    CancellationTokenSource? active;
    bool ready, loading, visible;
    Window? owner;
    string prefix = "", line = "";
    int lag;
    readonly string[] files = ["engine.bin","vad.bin","fa-00.bin","fa-01.bin","fa-02.bin","fa-03.bin"];

    const string ThemeKey = "ava.dark.v1";
    bool pageReady, disposed, attached, sleeping, starting;

    Task? modelLoad;

    // All entry points run on the MAUI UI dispatcher. Only one WebView may load.
    Task EnsureModel()
    {
        if (ready || disposed) return Task.CompletedTask;
        if (modelLoad is { IsCompleted: false }) return modelLoad;
        return modelLoad = LoadModel();
    }

    void ScheduleWarmup()
    {
        if (!pageReady || !attached || !visible || sleeping || disposed || ready || loading) return;
        Dispatcher.Dispatch(() =>
        {
            if (pageReady && attached && visible && !sleeping && !disposed && !ready &&
                !loading && active == null && !choosing)
                _ = EnsureModel();
        });
    }

    static void Phase(string name) => Android.Util.Log.Info("AvaStartup", name);
    static void Report(string phase, Exception error)
    {
        Android.Util.Log.Error("AvaStartup", phase + " / " + error.GetType().Name + " / " + error.StackTrace);
    }

    public MainPage()
    {
        try
        {
            Phase("4.5 layout");
            InitializeComponent();
            Phase("4.5 controls");
            Scope.Drawable = new AvaWave();
            ThemeSwitch.IsToggled = Preferences.Default.Get(ThemeKey, true);
            ApplyTheme(ThemeSwitch.IsToggled);
            ThemeSwitch.Toggled += (_, args) =>
            {
                ApplyTheme(args.Value);
                Preferences.Default.Set(ThemeKey, args.Value);
            };
            Note.Text = Preferences.Default.Get(Key, "");
            Mic.IsEnabled=Import.IsEnabled=true;
            Loaded += AttachTranscript;
            pageReady=true;
            Phase("4.5 ready");
        }
        catch(Exception ex)
        {
            Report("layout", ex);
            Content=new ScrollView { Content=new Label { Margin=24, FontSize=16,
                TextColor=Colors.White, BackgroundColor=Colors.Black,
                Text="خطای شروع آوا ۴٫۵ — "+ex.GetBaseException().Message } };
        }
    }

    void AttachTranscript(object? sender, EventArgs e)
    {
        Loaded -= AttachTranscript;
        attached=true;
        ScheduleWarmup();
        Note.HandlerChanged += ConfigureTranscript;
        ConfigureTranscript(null,EventArgs.Empty);
    }

    void ApplyTheme(bool dark)
    {
        this.BackgroundColor = Color.FromArgb(dark ? "#0E1320" : "#F4F7FB");
        Tint1.TextColor = Color.FromArgb(dark ? "#FFFFFF" : "#14263C");
        Tint2.TextColor = Color.FromArgb(dark ? "#77EAD2" : "#006A5E");
        Tint3.TextColor = Color.FromArgb(dark ? "#FFFFFF" : "#14263C");
        Tint4.Stroke = new SolidColorBrush(Color.FromArgb(dark ? "#324460" : "#D3DFEB"));
        Tint4.BackgroundColor = Color.FromArgb(dark ? "#182339" : "#FFFFFF");
        Status.TextColor = Color.FromArgb(dark ? "#C5D5F2" : "#314968");
        ClockLabel.TextColor = Color.FromArgb(dark ? "#FFFFFF" : "#14263C");
        Import.BackgroundColor = Color.FromArgb(dark ? "#203950" : "#D6F4ED");
        Import.TextColor = Color.FromArgb(dark ? "#91F5E0" : "#005F51");
        SwitchDraft.BackgroundColor = Color.FromArgb(dark ? "#243149" : "#E4EAF4");
        SwitchDraft.TextColor = Color.FromArgb(dark ? "#D0DBF0" : "#233F64");
        Heading.TextColor = Color.FromArgb(dark ? "#FFFFFF" : "#14263C");
        CountLabel.TextColor = Color.FromArgb(dark ? "#9EB0CC" : "#485D79");
        Tint5.BackgroundColor = Color.FromArgb(dark ? "#203950" : "#D6F4ED");
        Tint5.TextColor = Color.FromArgb(dark ? "#91F5E0" : "#005F51");
        Tint6.Stroke = new SolidColorBrush(Color.FromArgb(dark ? "#30415E" : "#BBCDE0"));
        Tint6.BackgroundColor = Color.FromArgb(dark ? "#151E30" : "#FFFFFF");
        Note.PlaceholderColor = Color.FromArgb(dark ? "#98A8C6" : "#596D85");
        Note.TextColor = Color.FromArgb(dark ? "#FFFFFF" : "#14263C");
        Tint7.TextColor = Color.FromArgb(dark ? "#A6B4CF" : "#475D75");
        Tint8.Color = Color.FromArgb(dark ? "#2B3D55" : "#CDD9E6");
        Tint9.TextColor = Color.FromArgb(dark ? "#77EAD2" : "#006A5E");
        Tint10.TextColor = Color.FromArgb(dark ? "#B6C6DE" : "#435B74");
        Actions.BackgroundColor = Color.FromArgb(dark ? "#111C2E" : "#EAF0F7");
        Tint11.BackgroundColor = Color.FromArgb(dark ? "#124638" : "#D3F4E2");
        Tint11.TextColor = Color.FromArgb(dark ? "#A0FFD1" : "#095536");
        Tint12.Fill = new SolidColorBrush(Color.FromArgb(dark ? "#78F4B6" : "#08754A"));
        Tint13.BackgroundColor = Color.FromArgb(dark ? "#1B385D" : "#D7E9FF");
        Tint13.TextColor = Color.FromArgb(dark ? "#C5E5FF" : "#114777");
        Tint14.Fill = new SolidColorBrush(Color.FromArgb(dark ? "#8AC7FF" : "#115A9B"));
        Tint15.BackgroundColor = Color.FromArgb(dark ? "#2B4063" : "#D6E1F1");
        Tint15.TextColor = Color.FromArgb(dark ? "#FFFFFF" : "#14263C");
        Tint16.BackgroundColor = Color.FromArgb(dark ? "#2B4063" : "#D6E1F1");
        Tint16.TextColor = Color.FromArgb(dark ? "#FFFFFF" : "#14263C");
        ClearText.BackgroundColor = Color.FromArgb(dark ? "#362538" : "#FFE3E6");
        ClearText.TextColor = Color.FromArgb(dark ? "#FFC1C8" : "#9E2133");
    }

    Android.Widget.EditText? editorView;
    bool followEnd=true, dragging;
    float fingerY;
    int pinnedY, scrollRevision;

    static int ScrollRange(Android.Widget.EditText edit) =>
        edit.Layout is { } layout ? Math.Max(0,layout.Height + edit.TotalPaddingTop +
            edit.TotalPaddingBottom - edit.Height) : 0;

    void ConfigureTranscript(object? sender, EventArgs e)
    {
        if(editorView is { Handle: var h } && h != IntPtr.Zero) editorView.Touch -= TouchTranscript;
        editorView=Note.Handler?.PlatformView as Android.Widget.EditText;
        if(editorView is not { } edit) return;
        edit.VerticalScrollBarEnabled=true;
        edit.ScrollBarFadeDuration=450;
        edit.Touch += TouchTranscript;
        PositionTranscript();
    }

    void TouchTranscript(object? sender, Android.Views.View.TouchEventArgs args)
    {
        if(sender is not Android.Widget.EditText edit || args.Event is not { } ev) return;
        var action=ev.ActionMasked;
        bool locked=Note.IsReadOnly;
        args.Handled=false;
        if(action==Android.Views.MotionEventActions.Down)
        {
            dragging=ScrollRange(edit)>0;
            if(!dragging) return;
            scrollRevision++;
            fingerY=ev.GetY();
            pinnedY=edit.ScrollY;
            edit.Parent?.RequestDisallowInterceptTouchEvent(true);
        }
        if(!dragging) return;
        // During recognition the editor is read-only. Scroll it directly without
        // asking Android to move the selection or show the soft keyboard.
        args.Handled=locked;
        if(action==Android.Views.MotionEventActions.Move && locked)
        {
            int range=ScrollRange(edit);
            pinnedY=Math.Clamp(pinnedY+(int)Math.Round(fingerY-ev.GetY()),0,range);
            fingerY=ev.GetY();
            followEnd=range-pinnedY<=4;
            edit.ScrollTo(0,pinnedY);
        }
        if(action is Android.Views.MotionEventActions.Up or Android.Views.MotionEventActions.Cancel)
        {
            dragging=false;
            edit.Parent?.RequestDisallowInterceptTouchEvent(false);
            pinnedY=edit.ScrollY;
            followEnd=ScrollRange(edit)-pinnedY<=4;
            if(locked) PositionTranscript();
        }
    }

    void PositionTranscript()
    {
        if(editorView is not { } edit) return;
        int revision=++scrollRevision;
        void ApplyPosition()
        {
            if(disposed || revision!=scrollRevision || !ReferenceEquals(editorView,edit) || edit.Handle==IntPtr.Zero || !edit.IsAttachedToWindow) return;
            int range=ScrollRange(edit);
            int y=followEnd && !dragging ? range : Math.Clamp(pinnedY,0,range);
            edit.ScrollTo(0,y);
        }
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(16),ApplyPosition);
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(55),ApplyPosition);
    }

    void OnLatest(object? sender,EventArgs e)
    {
        dragging=false;
        followEnd=true;
        Note.CursorPosition=Note.Text?.Length ?? 0;
        PositionTranscript();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        visible = true;
        if (owner == null && Window is { } window)
        {
            owner = window;
            window.Stopped += OnWindowStopped;
            window.Resumed += OnWindowResumed;
            window.Destroying += Destroy;
        }
        if(pageReady) Phase("4.5 visible");
        sleeping=false;
        ScheduleWarmup();
    }

    protected override void OnDisappearing()
    {
        visible = false;
        OnWindowStopped(this, EventArgs.Empty);
        base.OnDisappearing();
    }

    void OnWindowStopped(object? sender, EventArgs e)
    {
        sleeping=true;
        // Keep the model and any user-started session alive.
    }
    void OnWindowResumed(object? sender, EventArgs e)
    {
        sleeping=false;
        ScheduleWarmup();
    }
    void Destroy(object? sender, EventArgs e)
    {
        disposed=true;
        AvaMicService.End();
        active?.Cancel();
        if (owner != null) { owner.Stopped -= OnWindowStopped; owner.Resumed -= OnWindowResumed; owner.Destroying -= Destroy; owner = null; }
        ReleaseEngine();
    }
    void ReleaseEngine()
    {
        ready = false;
        var old = runtime;
        runtime = null;
        old?.Destroy();
        old?.Dispose();
    }

    sealed class LocalClient : Android.Webkit.WebViewClient
    {
        public MainPage? Host { get; set; }
        public LocalClient() { }
        public override bool OnRenderProcessGone(Browser? view, Android.Webkit.RenderProcessGoneDetail? detail)
        {
            if(Host is { } page && view!=null && ReferenceEquals(page.runtime,view))
            {
                Phase("WebView renderer stopped");
                page.ready=false;
                page.runtime=null;
                page.active?.Cancel();
                if(!page.disposed) page.Status.Text="موتور بسته شد. برای تلاش دوباره شروع را بزن.";
                view.Destroy();
            }
            return true;
        }
    }

    sealed class Answer : Java.Lang.Object, Android.Webkit.IValueCallback
    {
        internal readonly TaskCompletionSource<string> Source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void OnReceiveValue(Java.Lang.Object? value) => Source.TrySetResult(value?.ToString() ?? "null");
    }

    async Task<string> Evaluate(string script)
    {
        var browser = runtime ?? throw new InvalidOperationException("موتور بسته شد.");
        using var result = new Answer();
        browser.EvaluateJavascript(script, result);
        return await result.Source.Task.WaitAsync(TimeSpan.FromSeconds(25));
    }

    async Task<string> Exchange(string command, string data = "", string file = "")
    {
        // Only internal commands, constant asset names and base64 cross this boundary.
        var raw = await Evaluate($"exchange('{command}','{data}','{file}')");
        using var doc = JsonDocument.Parse(raw);
        var obj = doc.RootElement;
        if (obj.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("موتور اجرا نشد. نسخهٔ وب‌ویو اندروید را بررسی کن.");
        var error = obj.GetProperty("problem").GetString();
        if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
        lag = obj.GetProperty("backlog").GetInt32();
        if (obj.TryGetProperty("text", out var value))
        {
            line = value.GetString() ?? "";
            Note.Text = prefix.Length == 0 ? line : line.Length == 0 ? prefix : prefix + "\n" + line;
            PositionTranscript();
        }
        return obj.GetProperty("status").GetString() ?? "";
    }

    async Task WaitFor(string target, CancellationToken token=default)
    {
        for (int i=0; i<600; i++)
        {
            if (await Exchange("poll") == target) return;
            await Task.Delay(100,token);
        }
        throw new TimeoutException("موتور در زمان مقرر پاسخ نداد.");
    }

    async Task LoadModel()
    {
        if (ready || loading || disposed) return;
        Phase("4.5 loading engine");
        loading = true;
        Status.Text="بارگذاری مدل فارسی…";
        Actions.IsEnabled=SwitchDraft.IsEnabled=Import.IsEnabled=false;
        Mic.IsEnabled = !call && !choosing && !starting;
        Mic.Text = "شروع گفتار";
        try
        {
            ReleaseEngine();
            runtime = new Browser(Platform.CurrentActivity ?? throw new InvalidOperationException("صفحه هنوز آماده نیست."));
            runtime.SetWebViewClient(new LocalClient { Host=this });
            runtime.Settings.JavaScriptEnabled = true;
            runtime.Settings.AllowFileAccess = false;
            runtime.Settings.AllowContentAccess = false;
            runtime.Settings.BlockNetworkLoads = true;
            runtime.LoadDataWithBaseURL("https://offline.invalid/", Html, "text/html", "utf-8", null);
            for (int i=0; await Evaluate("typeof exchange === 'function'") != "true"; i++)
            {
                if (i>=100) throw new TimeoutException("وب‌ویو اندروید راه‌اندازی نشد.");
                await Task.Delay(50);
            }
            var buffer = new byte[98304];
            for (int i=0;i<files.Length;i++)
            {
                string name = files[i];
                Status.Text = $"بارگذاری مدل فارسی  {i+1} از ۶";
                await using var input = await FileSystem.OpenAppPackageFileAsync("Asr/"+name);
                long total=0;
                int n;
                while ((n = await input.ReadAsync(buffer.AsMemory())) > 0)
                {
                    await Exchange("chunk", Convert.ToBase64String(buffer,0,n));
                    total += n;
                }
                if(total<256) throw new IOException("فایل ناقص است — "+name);
                await Exchange("asset","",name);
            }
            Status.Text="آماده‌سازی موتور فارسی…";
            await Exchange("init");
            await WaitFor("ready");
            Phase("4.5 engine ready");
            ready=true;
            Status.Text="مدل فارسی آماده است";
        }
        catch(Exception ex) { Report("engine",ex); ReleaseEngine(); if(!disposed) Status.Text="خطای مدل — "+ex.Message; }
        finally { loading=false; if(!disposed && !starting && active==null) ResetButton(); }
    }

    void ResetButton()
    {
        Import.IsEnabled=true;
        Actions.IsEnabled=SwitchDraft.IsEnabled=true;
        Mic.Text=call ? "بازگشت به گفتار" : "شروع گفتار";
        Mic.IsEnabled=true;
        Mic.BackgroundColor=Color.FromArgb("#68EDD0");
        Note.IsReadOnly=false;
        PositionTranscript();
        ClearText.IsEnabled=true;
    }

    async void OnMic(object? sender, EventArgs e)
    {
        if (active != null) { Mic.IsEnabled=false; active.Cancel(); return; }
        if (choosing && !importing) return;
        if (disposed || sleeping) return;
        if (call && loading) return;
        if (call) { ShowDraft(false); Status.Text="آمادهٔ گفتار"; return; }
        if (starting) return;
        starting=true;
        Import.IsEnabled=SwitchDraft.IsEnabled=Actions.IsEnabled=false;
        Mic.IsEnabled=false;
        Task? capture=null;
        var meter=Dispatcher.CreateTimer();
        meter.Interval=TimeSpan.FromMilliseconds(100);
        bool started=false;
        try
        {
            if (await Permissions.RequestAsync<Permissions.Microphone>() != PermissionStatus.Granted)
            {
                Status.Text="مجوز میکروفون را در تنظیمات گوشی فعال کن.";
                return;
            }
            if (!visible || sleeping || disposed) return;
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
                await Permissions.RequestAsync<Permissions.PostNotifications>();
            if (!visible || sleeping || disposed) return;
            active=new CancellationTokenSource();
            var token=active.Token;
            var wave=new AvaWave();
            Scope.Drawable=wave;
            Note.Unfocus();
            followEnd=true;
            Note.IsReadOnly=true;
            PositionTranscript();
            ClearText.IsEnabled=false;
            prefix=Note.Text?.TrimEnd() ?? "";
            line="";
            await AvaMicService.BeginAsync(() => active?.Cancel());
            if (token.IsCancellationRequested || disposed) return;
            var modelReady=EnsureModel();
            // Up to 5 minutes of pending mono PCM at 16 kHz, about 9.6 MB.
            var channel=Channel.CreateBounded<byte[]>(3750);
            bool full=false;
            long submitted=0;
            capture=Task.Run(()=>ReadMicrophone(channel.Writer,wave,token,()=>{
                Volatile.Write(ref full,true);
            }));
            Mic.BackgroundColor=Color.FromArgb("#FF9386");
            Mic.Text="توقف و نهایی کردن";
            Mic.IsEnabled=true;
            Status.Text="در حال شنیدن…";
            meter.Tick+=(_,_)=>{
                if (sleeping || disposed) return;
                Scope.Invalidate();
                long count=wave.Samples, seconds=count/16000;
                ClockLabel.Text=$"{seconds/60:00}:{seconds%60:00}";
                long pending=Math.Max(0,count-submitted)/16000;
                if(token.IsCancellationRequested || Volatile.Read(ref full))
                {
                    Mic.IsEnabled=false;
                    string msg=Volatile.Read(ref full) ? "ضبط برای حفظ حافظه متوقف شد." : "ضبط متوقف شد.";
                    Status.Text=pending>0 ? $"{msg} حدود {pending} ثانیه صدا در صف است." : "نهایی کردن متن…";
                }
                else if (loading) Status.Text="در حال ضبط • آماده‌سازی مدل…";
                else Status.Text=pending>=2 ? $"در حال ضبط • حدود {pending} ثانیه صدا در صف است." : "در حال شنیدن…";
            };
            meter.Start();
            capture = EndServiceWhenMicStops(capture);
            await modelReady;
            if (disposed || !ready) return;
            started=true;
            await Exchange("start");
            // The mic continues independently while the engine catches up.
            // Stop cancels capture only. Always drain accepted audio before finishing.
            var batch=new byte[4*1280*2];
            while(await channel.Reader.WaitToReadAsync())
            {
                int used=0;
                while(used<=batch.Length-2560 && channel.Reader.TryRead(out var block))
                {
                    Buffer.BlockCopy(block,0,batch,used,block.Length);
                    used+=block.Length;
                }
                await Exchange("audio",Convert.ToBase64String(batch,0,used));
                submitted+=used/2;
                long start=Environment.TickCount64;
                while(lag>=4)
                {
                    if(Environment.TickCount64-start>90000)
                        throw new TimeoutException("موتور ۹۰ ثانیه پاسخی نداد. متن موجود را کپی کن.");
                    await Task.Delay(60);
                    await Exchange("poll");
                }
            }
            await capture;
            Mic.IsEnabled=false;
            Status.Text="نهایی کردن متن…";
            await Exchange("stop");
            await WaitFor("done");
            started=false;
            Preferences.Default.Set(Key,Note.Text ?? "");
            Status.Text=full ? "صف صدا پر شد. صدای دریافت‌شده تا توقف پردازش شد." :
                string.IsNullOrWhiteSpace(line) ? "گفتاری تشخیص داده نشد." : "متن آمادهٔ ویرایش است.";
        }
        catch(Exception ex)
        {
            if(started) { ReleaseEngine(); Preferences.Default.Set(Key,Note.Text ?? ""); }
            Status.Text="خطا — "+ex.Message;
        }
        finally
        {
            meter.Stop();
            starting=false;
            active?.Cancel();
            if(capture!=null) { try { await capture; } catch { /* reported above */ } }
            AvaMicService.End();
            active?.Dispose(); active=null;
            if (!disposed) ResetButton();
        }
    }

    static async Task EndServiceWhenMicStops(Task microphone)
    {
        try { await microphone; } finally { AvaMicService.End(); }
    }

    static void ReadMicrophone(ChannelWriter<byte[]> output,AvaWave wave,CancellationToken cancel,Action queueFull)
    {
        try
        {
            const int rate=16000;
            var min=Media.AudioRecord.GetMinBufferSize(rate,Media.ChannelIn.Mono,Media.Encoding.Pcm16bit);
            if(min<=0) throw new IOException("ضبط ۱۶ کیلوهرتز در دسترس نیست.");
            using var mic=new Media.AudioRecord(Media.AudioSource.Mic,rate,Media.ChannelIn.Mono,
                Media.Encoding.Pcm16bit,Math.Max(16384,min*2));
            try
            {
                mic.StartRecording();
                if(mic.RecordingState!=Media.RecordState.Recording) throw new IOException("میکروفون در دسترس نیست.");
                var data=new short[1280];
                while(!cancel.IsCancellationRequested)
                {
                    int n=mic.Read(data,0,data.Length);
                    if(n<=0) throw new IOException($"خطای میکروفون ({n})");
                    wave.Add(data,n);
                    byte[] pcm=new byte[n*2];
                    Buffer.BlockCopy(data,0,pcm,0,pcm.Length);
                    if(!output.TryWrite(pcm))
                    {
                        mic.Stop();
                        queueFull();
                        try { output.WriteAsync(pcm,cancel).AsTask().GetAwaiter().GetResult(); }
                        catch(OperationCanceledException) { }
                        return;
                    }
                }
                mic.Stop();
            }
            finally { mic.Release(); }
        }
        finally { output.TryComplete(); }
    }

    void OnChanged(object? sender, TextChangedEventArgs e)
    {
        string value=e.NewTextValue ?? "";
        if(!Note.IsReadOnly) scrollRevision++;
        CountLabel.Text=$"{value.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Length} واژه";
        if(active==null && !importing) Preferences.Default.Set(DraftKey,value);
    }

    async void OnCopy(object? sender, EventArgs e)
    {
        if(string.IsNullOrWhiteSpace(Note.Text)) return;
        await Clipboard.Default.SetTextAsync(Note.Text);
        if(active==null) Status.Text="متن کپی شد.";
    }

    async void OnClear(object? sender, EventArgs e)
    {
        if(active==null && !string.IsNullOrEmpty(Note.Text) &&
            await DisplayAlertAsync("پاک کردن متن","تمام متن پاک شود؟","پاک کن","انصراف"))
            Note.Text="";
    }

    const string CallKey = "ava.call.v1";
    bool call, importing, choosing;
    string DraftKey => call ? CallKey : Key;
    static MainActivity Phone => Platform.CurrentActivity as MainActivity ??
        throw new InvalidOperationException("صفحه هنوز آماده نیست.");

    void ShowDraft(bool showCall)
    {
        followEnd=true;
        call = showCall;
        Heading.Text = call ? "متن آخرین تماس" : "متن گفتار";
        SwitchDraft.Text = call ? "بازگشت به گفتار" : "آخرین تماس";
        Note.Text = Preferences.Default.Get(DraftKey, "");
        ClockLabel.Text = "00:00";
        Scope.Drawable = new AvaWave();
        Scope.Invalidate();
        ResetButton();
    }

    void OnSwitch(object? sender, EventArgs e)
    {
        if (active!=null || choosing || loading) return;
        ShowDraft(!call);
        Status.Text = call ? "متن تماس را بررسی و ذخیره کن." : "آمادهٔ گفتار";
    }

    bool GetMessage(out string message)
    {
        message = Note.Text?.Trim() ?? "";
        if (message.Length==0) Status.Text="متنی برای ارسال یا ذخیره وجود ندارد.";
        return message.Length>0 && active==null;
    }

    void OnWhatsApp(object? sender, EventArgs e)
    {
        if (!GetMessage(out var text)) return;
        try
        {
            foreach (var package in new[]{"com.whatsapp","com.whatsapp.w4b"})
            {
                using var send = new Android.Content.Intent(Android.Content.Intent.ActionSend);
                send.SetType("text/plain");
                send.SetPackage(package);
                send.PutExtra(Android.Content.Intent.ExtraText,text);
                try { Phone.StartActivity(send); return; }
                catch(Android.Content.ActivityNotFoundException) { }
            }
            Status.Text="واتساپ یا واتساپ بیزینس پیدا نشد.";
        }
        catch(Exception ex) { Status.Text="باز کردن واتساپ ممکن نشد — "+ex.Message; }
    }

    void OnSms(object? sender, EventArgs e)
    {
        if(!GetMessage(out var text)) return;
        try
        {
            using var send = new Android.Content.Intent(Android.Content.Intent.ActionSendto,Android.Net.Uri.Parse("smsto:"));
            send.PutExtra("sms_body",text);
            send.PutExtra(Android.Content.Intent.ExtraText,text);
            Phone.StartActivity(send);
        }
        catch(Exception ex) { Status.Text="برنامهٔ پیامک باز نشد — "+ex.Message; }
    }

    async void OnSave(object? sender, EventArgs e)
    {
        if(choosing || !GetMessage(out var text)) return;
        choosing=true;
        try
        {
            var uri=await Phone.DocumentAsync(true);
            if(uri==null) return;
            await using(var stream=Phone.ContentResolver!.OpenOutputStream(uri,"wt") ?? throw new IOException("فایل باز نشد."))
                await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(text));
            Status.Text="فایل متنی ذخیره شد.";
        }
        catch(Exception ex) { Status.Text="ذخیره انجام نشد — "+ex.Message; }
        finally { choosing=false; }
    }

    async void OnImport(object? sender, EventArgs e)
    {
        if(starting || loading || disposed || active!=null || choosing) return;
        if(!ready) { choosing=true; try { await EnsureModel(); } finally { choosing=false; } if(!ready || !visible || sleeping || disposed) return; }
        choosing=true;
        Import.IsEnabled=Mic.IsEnabled=SwitchDraft.IsEnabled=Actions.IsEnabled=false;
        Task? decode=null;
        bool started=false;
        try
        {
            if(!string.IsNullOrWhiteSpace(Preferences.Default.Get(CallKey,"")) &&
                !await DisplayAlertAsync("متن آخرین تماس","اگر تبدیل موفق باشد، متن تماس قبلی جایگزین می‌شود. برای نگه‌داشتن آن ابتدا ذخیره‌اش کن.","ادامه","انصراف")) return;
            var uri=await Phone.DocumentAsync(false);
            if(uri==null) return;
            active=new CancellationTokenSource();
            importing=true;
            var token=active.Token;
            var wave=new AvaWave();
            Scope.Drawable=wave;
            Note.Unfocus();
            followEnd=true;
            Note.IsReadOnly=true;
            PositionTranscript();
            Heading.Text="تبدیل صدای تماس";
            Note.Text="";
            prefix=line="";
            Mic.Text="لغو تبدیل";
            Mic.IsEnabled=true;
            Mic.BackgroundColor=Color.FromArgb("#FF9386");
            Status.Text="در حال خواندن فایل…";
            started=true;
            await Exchange("beginFile");
            var channel=Channel.CreateBounded<byte[]>(3);
            decode=Task.Run(()=>DecodeFile(uri,channel.Writer,token));
            long samples=0;
            await foreach (var block in channel.Reader.ReadAllAsync(token))
            {
                token.ThrowIfCancellationRequested();
                await Exchange("filePcm",Convert.ToBase64String(block));
                var deadline=DateTime.UtcNow.AddSeconds(90);
                while(lag>1)
                {
                    if(DateTime.UtcNow>deadline) throw new TimeoutException("موتور پاسخ نداد.");
                    await Task.Delay(60,token);
                    await Exchange("poll");
                }
                samples+=block.Length/2;
                var pcm=new short[block.Length/2];
                Buffer.BlockCopy(block,0,pcm,0,block.Length);
                for(int i=0;i<pcm.Length;i+=640)
                {
                    var slice=pcm[i..Math.Min(i+640,pcm.Length)];
                    wave.Add(slice,slice.Length);
                }
                Scope.Invalidate();
                ClockLabel.Text=$"{samples/960000:00}:{samples/16000%60:00}";
                Status.Text="تبدیل آفلاین تماس… صفحه را باز نگه دار.";
            }
            await decode;
            if(samples==0) throw new IOException("فایل صدا خالی است.");
            token.ThrowIfCancellationRequested();
            await Exchange("finishFile");
            await WaitFor("done",token);
            token.ThrowIfCancellationRequested();
            started=false;
            if(!string.IsNullOrWhiteSpace(line))
            {
                Preferences.Default.Set(CallKey,line);
                call=true;
                Status.Text="متن تماس ذخیره شد. برای نسخهٔ جداگانه «ذخیره متن» را بزن.";
            }
            else Status.Text="گفتاری تشخیص داده نشد. متن قبلی حفظ شد.";
        }
        catch(OperationCanceledException) { Status.Text="تبدیل لغو شد."; }
        catch(Exception ex) { Status.Text="خطای تبدیل — "+ex.Message; }
        finally
        {
            active?.Cancel();
            if(decode!=null) { try { await decode; } catch { } }
            if(started)
            {
                try { await Exchange("abortFile"); await WaitFor("done"); }
                catch { ReleaseEngine(); }
            }
            active?.Dispose(); active=null;
            importing=choosing=false;
            ShowDraft(call);
        }
    }

    // Decode using Android codecs, mix channels to mono and resample continuously.
    static void DecodeFile(Android.Net.Uri uri,ChannelWriter<byte[]> output,CancellationToken cancel)
    {
        try
        {
            using var extractor=new Media.MediaExtractor();
            extractor.SetDataSource(Android.App.Application.Context,uri,null);
            int track=-1;
            for(int i=0;i<extractor.TrackCount;i++)
            {
                using var fmt=extractor.GetTrackFormat(i);
                if(fmt.GetString("mime")?.StartsWith("audio/")==true) { track=i; break; }
            }
            if(track<0) throw new IOException("فایل ترک صوتی ندارد.");
            extractor.SelectTrack(track);
            using var format=extractor.GetTrackFormat(track);
            using var codec=Media.MediaCodec.CreateDecoderByType(format.GetString("mime")!)!;
            codec.Configure(format,null,null,Media.MediaCodecConfigFlags.None);
            codec.Start();
            try
            {
                using var info=new Media.MediaCodec.BufferInfo();
                int rate=format.GetInteger("sample-rate"), channels=format.GetInteger("channel-count"),encoding=2;
                bool inputEnded=false;
                byte[] chunk=new byte[32000];
                int offset=0;
                long phase=0, sum=0;
                var deadline=DateTime.UtcNow.AddSeconds(25);
                while(true)
                {
                    cancel.ThrowIfCancellationRequested();
                    if(DateTime.UtcNow>deadline) throw new IOException("خواندن فایل متوقف شد.");
                    int input=inputEnded ? -1 : codec.DequeueInputBuffer(5000);
                    if(input>=0)
                    {
                        using var buf=codec.GetInputBuffer(input)!;
                        buf.Clear();
                        int n=extractor.ReadSampleData(buf,0);
                        inputEnded=n<0;
                        codec.QueueInputBuffer(input,0,Math.Max(0,n),inputEnded?0:extractor.SampleTime,
                            inputEnded ? Media.MediaCodecBufferFlags.EndOfStream : 0);
                        if(!inputEnded) extractor.Advance();
                    }
                    int id=codec.DequeueOutputBuffer(info,10000);
                    if(id==-2)
                    {
                        using var f=codec.OutputFormat;
                        rate=f.GetInteger("sample-rate"); channels=f.GetInteger("channel-count");
                        encoding=f.ContainsKey("pcm-encoding")?f.GetInteger("pcm-encoding"):2;
                        if(encoding!=2 && encoding!=4) throw new IOException("قالب نمونهٔ صدا پشتیبانی نمی‌شود.");
                        phase=sum=0;
                    }
                    if(id<0) continue;
                    try
                    {
                        if(rate<=0 || channels<=0) throw new IOException("نرخ یا کانال صوتی نامعتبر است.");
                        if(info.Size>0 && (info.Flags & Media.MediaCodecBufferFlags.CodecConfig)==0)
                        {
                            using var b=codec.GetOutputBuffer(id)!;
                            b.Position(info.Offset);
                            var src=new byte[info.Size];
                            b.Get(src);
                            int width=encoding==4?4:2;
                            for(int p=0;p+width*channels<=src.Length;p+=width*channels)
                            {
                                long mono=0;
                                for(int c=0;c<channels;c++)
                                    mono+=width==2?BitConverter.ToInt16(src,p+2*c):
                                        (int)(Math.Clamp(BitConverter.ToSingle(src,p+4*c),-1f,1f)*32767);
                                mono/=channels;
                                long remaining=16000;
                                while(remaining>0)
                                {
                                    long part=Math.Min(remaining,rate-phase);
                                    sum+=mono*part; phase+=part; remaining-=part;
                                    if(phase==rate)
                                    {
                                        int sample=(int)(sum/rate);
                                        chunk[offset++]=(byte)sample;
                                        chunk[offset++]=(byte)(sample>>8);
                                        phase=sum=0;
                                        if(offset==chunk.Length)
                                        {
                                            output.WriteAsync(chunk,cancel).AsTask().GetAwaiter().GetResult();
                                            chunk=new byte[32000]; offset=0;
                                        }
                                    }
                                }
                            }
                        }
                    }
                    finally { codec.ReleaseOutputBuffer(id,false); }
                    deadline=DateTime.UtcNow.AddSeconds(25);
                    if((info.Flags & Media.MediaCodecBufferFlags.EndOfStream)!=0) break;
                }
                if(offset>0) output.WriteAsync(chunk[..offset],cancel).AsTask().GetAwaiter().GetResult();
            }
            finally { codec.Stop(); codec.Release(); extractor.Release(); }
        }
        finally { output.TryComplete(); }
    }

    // Adapted from TinyASR Desktop's engine.js. Runs only packaged code and bytes.
    const string Html = """
<!doctype html><meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline' 'wasm-unsafe-eval' blob:; worker-src blob:; connect-src 'none'">
<script id="src" type="text/plain">
'use strict';
let api, model, session;
const send = (type, data={}) => postMessage({type,...data});
const view = () => new Uint8Array(api.memory.buffer);
function read(ptr){
  if (!ptr) throw Error('Empty TinyASR response');
  const bytes=view();
  return new TextDecoder().decode(bytes.subarray(ptr,bytes.indexOf(0,ptr)));
}
function allocate(bytes, fn){
  const ptr=api.tinyasr_alloc(bytes.byteLength);
  try { view().set(new Uint8Array(bytes.buffer,bytes.byteOffset,bytes.byteLength),ptr); return fn(ptr); }
  finally { api.tinyasr_dealloc(ptr,bytes.byteLength); }
}
function checked(fn){
  return allocate(new Uint8Array(512), err=>{
    const ptr=fn(err);
    if (!ptr) throw Error(read(err));
    return ptr;
  });
}
function open(live){
  return allocate(new TextEncoder().encode('fa\0'), lang=>checked(err=>live
    ? api.tinyasr_session_new(model,lang,api.tinyasr_clock(),4,0,err,512)
    : api.tinyasr_file_new(model,lang,4,err,512)));
}
let assets={};
async function inflate(...names){
  const stream=new Blob(names.map(n=>assets[n])).stream().pipeThrough(new DecompressionStream('gzip'));
  return new Uint8Array(await new Response(stream).arrayBuffer());
}
async function init(){
  const [wasm,fa,vad]=await Promise.all([
    assets['engine.bin'],
    inflate('fa-00.bin','fa-01.bin','fa-02.bin','fa-03.bin'),
    inflate('vad.bin')
  ]);
  api=(await WebAssembly.instantiate(wasm,{env:{now:()=>performance.now()/1000}})).instance.exports;
  model=allocate(fa,a=>allocate(vad,v=>checked(err=>api.tinyasr_load(a,fa.length,v,vad.length,err,512))));
  assets=null; send('ready');
}
let fileHandle=0;
function drainFile(){
 let ptr;
 while((ptr=api.tinyasr_file_next(fileHandle))) {
   send('events',{items:[{type:'commit',words:JSON.parse(read(ptr))}]});
 }
}
function fail(err){send('error',{message:String(err)})}
onmessage=({data:{type,x,name}})=>{
  try{
    switch(type){
      case 'asset':assets[name]=x;break;
      case 'init':init().catch(fail);break;
      case 'beginFile':fileHandle=open(false);break;
      case 'filePcm':
        allocate(x,p=>api.tinyasr_file_push(fileHandle,p,x.length));
        drainFile();send('ack');break;
      case 'finishFile':
      case 'abortFile':
        if(fileHandle){
          try {if(type==='finishFile'){api.tinyasr_file_finish(fileHandle);drainFile();}}
          finally {api.tinyasr_file_free(fileHandle);fileHandle=0;}
        }
        send('done');break;
      case 'start':session=open(true);break;
      case 'audio':
        if(session)send('events',{items:allocate(x,p=>JSON.parse(read(api.tinyasr_session_push(session,p,x.length))))});
        send('ack');break;
      case 'stop':
        if(session){
          send('events',{items:JSON.parse(read(api.tinyasr_session_finish(session)))});
          api.tinyasr_session_free(session);session=0;
        }
        send('done');break;
    }
  }catch(err){fail(err)}
};
</script>
<script>
'use strict';
let status='loading', problem='', parts=[], latest=[], draft=[], backlog=0, revision=0, seen=0;
function error(e){ problem=String(e); status='error'; }
const worker=new Worker(URL.createObjectURL(new Blob([document.getElementById('src').textContent],{type:'text/javascript'})));
worker.onerror=e=>error(e.message||'Worker failed');
worker.onmessage=({data:m})=>{
 if(m.type==='error') error(m.message);
 if(status==='error') return;
 if(m.type==='ack') backlog--;
 if(m.type==='ready') status='ready';
 if(m.type==='events') for(const e of m.items){
   if(e.type==='replace'){latest=e.words;draft=[]}
   if(e.type==='commit'){latest.push(...e.words);draft=[]}
   if(e.type==='partial')draft=[...e.open,...e.tail];
   revision++;
 }
 if(m.type==='done'){draft=[];revision++;status='done'}
};
function decode(s){
 let b=atob(s),a=new Uint8Array(b.length);
 for(let i=0;i<b.length;i++)a[i]=b.charCodeAt(i);
 return a;
}
function exchange(action,data,name){
 try {
  if(status!=='error') switch(action){
    case 'chunk':parts.push(decode(data));break;
    case 'asset':{
      let x=new Uint8Array(parts.reduce((n,a)=>n+a.length,0)),p=0;
      for(let a of parts){x.set(a,p);p+=a.length}
      parts=[];worker.postMessage({type:'asset',name,x},[x.buffer]);break;
    }
    case 'init':worker.postMessage({type:'init'});break;
    case 'beginFile':
      latest=[];draft=[];backlog=0;status='file';revision++;
      worker.postMessage({type:action});break;
    case 'finishFile':
    case 'abortFile':
      status='waiting';worker.postMessage({type:action});break;
    case 'start':latest=[];draft=[];backlog=0;status='live';revision++;worker.postMessage({type:'start'});break;
    case 'filePcm':
    case 'audio':{
      const a=new Int16Array(decode(data).buffer),x=Float32Array.from(a,n=>n/32768);
      backlog++;worker.postMessage({type:action,x},[x.buffer]);break;
    }
    case 'stop':status='waiting';worker.postMessage({type:'stop'});break;
  }
 }catch(e){error(e)}
 let result={status,problem,backlog};
 if(revision!==seen){
   result.text=latest.concat(draft).map((w,i)=>(i&&!w.join?' ':'')+w.text).join('');
   seen=revision;
 }
 return result;
}
</script>
""";
}
