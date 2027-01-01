using Android.Content;
using Android.App;
using Android.Content.PM;

[assembly: UsesPermission("android.permission.RECORD_AUDIO")]
[assembly: UsesPermission("android.permission.FOREGROUND_SERVICE")]
[assembly: UsesPermission("android.permission.FOREGROUND_SERVICE_MICROPHONE")]
[assembly: UsesPermission("android.permission.POST_NOTIFICATIONS")]
namespace AVATranslate;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation |
        ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize |
        ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
}

[Service(Exported=false,
    ForegroundServiceType=Android.Content.PM.ForegroundService.TypeMicrophone)]
public sealed class AvaMicService : Android.App.Service
{
    const string ChannelId="ava.mic.v1";
    const string StopAction="AVATranslate.Ava.STOP";
    static TaskCompletionSource<bool>? pendingStart;
    static Action? stopCapture;
    static Android.Content.Context App => Android.App.Application.Context;

    public static async Task BeginAsync(Action stop)
    {
        if (stopCapture!=null) throw new InvalidOperationException("ضبط دیگری در جریان است.");
        stopCapture=stop;
        var source=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        pendingStart=source;
        try
        {
            using var request=new Intent(App,typeof(AvaMicService));
            if (OperatingSystem.IsAndroidVersionAtLeast(26)) App.StartForegroundService(request);
            else App.StartService(request);
            await source.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch { End(); throw; }
        finally { pendingStart=null; }
    }

    public static void End()
    {
        if(stopCapture==null) return;
        stopCapture=null;
        pendingStart?.TrySetCanceled();
        using var request=new Intent(App,typeof(AvaMicService));
        App.StopService(request);
    }

    public override Android.OS.IBinder? OnBind(Intent? intent)=>null;

    public override StartCommandResult OnStartCommand(Intent? intent,StartCommandFlags flags,int startId)
    {
        if(intent?.Action==StopAction || stopCapture==null)
        {
            stopCapture?.Invoke();
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        try
        {
            var manager=(NotificationManager)GetSystemService(NotificationService)!;
            if(OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                using var channel=new NotificationChannel(ChannelId,"ضبط گفتار مترجم آوا",NotificationImportance.Low);
                manager.CreateNotificationChannel(channel);
            }
            var options=PendingIntentFlags.UpdateCurrent;
            if(OperatingSystem.IsAndroidVersionAtLeast(23)) options|=PendingIntentFlags.Immutable;
            using var stop=new Intent(this,typeof(AvaMicService));
            stop.SetAction(StopAction);
            using var back=new Intent(this,typeof(MainActivity));
            back.AddFlags(ActivityFlags.SingleTop|ActivityFlags.ClearTop);
            using var cancel=PendingIntent.GetService(this,72,stop,options);
            using var open=PendingIntent.GetActivity(this,73,back,options);
#pragma warning disable CS0618, CA1422
            using var b=OperatingSystem.IsAndroidVersionAtLeast(26)
                ? new Notification.Builder(this,ChannelId) : new Notification.Builder(this);
            b.SetSmallIcon(Android.Resource.Drawable.IcDialogInfo);
            b.SetContentTitle("مترجم آوا در حال ضبط گفتار است");
            b.SetContentText("برای بازگشت به برنامه لمس کن.");
            b.SetContentIntent(open);
            b.SetOngoing(true);
            b.SetOnlyAlertOnce(true);
            b.AddAction(Android.Resource.Drawable.IcMediaPause,"توقف ضبط",cancel);
            using var note=b.Build();
            if(OperatingSystem.IsAndroidVersionAtLeast(30))
                StartForeground(4551,note,Android.Content.PM.ForegroundService.TypeMicrophone);
            else StartForeground(4551,note);
#pragma warning restore CS0618, CA1422
            pendingStart?.TrySetResult(true);
        }
        catch(Exception ex)
        {
            pendingStart?.TrySetException(ex);
            StopSelf();
        }
        return StartCommandResult.NotSticky;
    }

    public override void OnTaskRemoved(Intent? rootIntent)
    {
        stopCapture?.Invoke();
        StopSelf();
        base.OnTaskRemoved(rootIntent);
    }

    public override void OnDestroy()
    {
        stopCapture?.Invoke();
        pendingStart?.TrySetCanceled();
        base.OnDestroy();
    }
}
