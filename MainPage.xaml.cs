using System.Text.Json;
using System.Threading.Channels;
using Browser = Android.Webkit.WebView;
using Media = Android.Media;

namespace AVATranslate;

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
                !loading && active == null)
                _ = EnsureModel();
        });
    }

    static void Phase(string name) => Android.Util.Log.Info("AvaStartup", name);
    static void Report(string phase, Exception error)
    {
        Android.Util.Log.Error("AvaStartup", phase + " / " + error.GetType().Name + " / " + error.StackTrace);
    }

    static void ApplyTheme(bool dark)
    {
        if (Application.Current is { } app)
            app.UserAppTheme = dark ? AppTheme.Dark : AppTheme.Light;
    }

    public MainPage()
    {
        try
        {
            Phase("layout");
            InitializeComponent();
            Phase("controls");
            Scope.Drawable = new AvaWave();
            ThemeSwitch.IsToggled = Application.Current?.UserAppTheme == AppTheme.Dark;
            ThemeSwitch.Toggled += (_, args) =>
            {
                ApplyTheme(args.Value);
                Preferences.Default.Set(App.ThemeKey, args.Value);
            };
            ConfigureSpeech();
            Note.Text = Preferences.Default.Get(Key, "");
            Mic.IsEnabled=true;
            Loaded += AttachTranscript;
            pageReady=true;
            Phase("ready");
        }
        catch(Exception ex)
        {
            Report("layout", ex);
            Content=new ScrollView { Content=new Label { Margin=24, FontSize=16,
                TextColor=Colors.White, BackgroundColor=Colors.Black,
                Text="خطای شروع مترجم آوا — "+ex.GetBaseException().Message } };
        }
    }

    void AttachTranscript(object? sender, EventArgs e)
    {
        Loaded -= AttachTranscript;
        attached=true;
        RequestTranslation();
        ScheduleWarmup();
        Note.HandlerChanged += ConfigureTranscript;
        ConfigureTranscript(null,EventArgs.Empty);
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
        if(pageReady) Phase("visible");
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
        StopPlayback();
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
        StopPlayback();
        speaker?.Dispose();
        StopTranslation();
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
        Phase("loading engine");
        loading = true;
        Status.Text="بارگذاری مدل فارسی…";
        Mic.IsEnabled = !starting;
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
            Phase("engine ready");
            ready=true;
            Status.Text="مدل فارسی آماده است";
        }
        catch(Exception ex) { Report("engine",ex); ReleaseEngine(); if(!disposed) Status.Text="خطای مدل — "+ex.Message; }
        finally { loading=false; if(!disposed && !starting && active==null) ResetButton(); }
    }

    void ResetButton()
    {
        Mic.Text="شروع گفتار";
        Mic.IsEnabled=true;
        Mic.BackgroundColor=Color.FromArgb("#68EDD0");
        Note.IsReadOnly=false;
        PositionTranscript();
        ClearText.IsEnabled=true;
    }

    async void OnMic(object? sender, EventArgs e)
    {
        if (active != null) { Mic.IsEnabled=false; active.Cancel(); return; }
        if (disposed || sleeping) return;
        if (starting) return;
        StopPlayback();
        Listen.IsEnabled = false;
        bool recognized = false;
        starting=true;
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
            Mic.Text="توقف";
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
            recognized = !string.IsNullOrWhiteSpace(line);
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
            if (!disposed)
            {
                ResetButton();
                if (recognized && !sleeping) pendingSpeech = true;
                RefreshPlayback();
            }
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
        if (!Note.IsReadOnly) scrollRevision++;
        if (active == null) Preferences.Default.Set(Key, e.NewTextValue ?? "");
        if (attached && !disposed)
        {
            StopPlayback();
            pendingSpeech = !starting && active == null && !sleeping;
            Listen.IsEnabled = false;
            RequestTranslation();
        }
    }

    async void OnCopy(object? sender, EventArgs e)
    {
        var value = ReferenceEquals(sender, CopyEnglish) ? English.Text : Note.Text;
        if (string.IsNullOrWhiteSpace(value)) return;
        try
        {
            await Clipboard.Default.SetTextAsync(value);
            if (active == null) Status.Text = "متن کپی شد.";
        }
        catch (Exception) { Status.Text = "کپی انجام نشد."; }
    }

    async void OnShare(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(English.Text)) return;
        try { await Share.Default.RequestAsync(new ShareTextRequest { Text = English.Text, Title = "اشتراک ترجمه" }); }
        catch (Exception) { Status.Text = "اشتراک‌گذاری انجام نشد."; }
    }

    async void OnClear(object? sender, EventArgs e)
    {
        if (active == null && !string.IsNullOrEmpty(Note.Text) &&
            await DisplayAlertAsync("پاک کردن", "متن فارسی و ترجمه پاک شوند؟", "پاک کن", "انصراف"))
            Note.Text = "";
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
