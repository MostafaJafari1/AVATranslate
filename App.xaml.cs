namespace AVATranslate;

public partial class App : Application
{
    internal const string ThemeKey = "ava.dark.v1";

    public App()
    {
        InitializeComponent();
        UserAppTheme = Preferences.Default.Get(ThemeKey, true) ? AppTheme.Dark : AppTheme.Light;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        // This single-screen app needs no Shell or navigation toolbar.
        return new Window(new MainPage());
    }
}
