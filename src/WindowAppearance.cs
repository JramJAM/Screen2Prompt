using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace JAMScreen2Prompt;

public partial class MainWindow
{
    private AppAppearance appearance;

    private void WatchAppearance()
    {
        SystemParameters.StaticPropertyChanged += SystemAppearanceChanged;
        var background = DependencyPropertyDescriptor.FromProperty(BackgroundProperty, Surface.GetType());
        background.AddValueChanged(Surface, SurfaceChanged);
        Closed += (_, _) =>
        {
            background.RemoveValueChanged(Surface, SurfaceChanged);
            SystemParameters.StaticPropertyChanged -= SystemAppearanceChanged;
        };
        Loaded += (_, _) => ShowAppearance();
        ApplyAppearance();
    }

    private void SystemAppearanceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(SystemParameters.HighContrast))
            Dispatcher.InvokeAsync(ApplyAppearance);
    }

    // The visible Fluent surface can be dark while the window itself is transparent.
    private void SurfaceChanged(object? sender, EventArgs args) =>
        Dispatcher.InvokeAsync(() => { if (IsLoaded) ShowAppearance(); });

    private bool IsDark
    {
        get
        {
            if (!SystemParameters.HighContrast && appearance != AppAppearance.System)
                return appearance == AppAppearance.Dark;
            var color = Surface.Background is SolidColorBrush brush ? brush.Color : SystemColors.WindowColor;
            return 299 * color.R + 587 * color.G + 114 * color.B < 128000;
        }
    }

    private void ToggleAppearance(object sender, RoutedEventArgs e) =>
        ChangeAppearance(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));

    private void ResetAppearance(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ChangeAppearance(true);
    }

    internal void ChangeAppearance(bool reset)
    {
        appearance = reset ? AppAppearance.System : IsDark ? AppAppearance.Light : AppAppearance.Dark;
        ApplyAppearance();
        Save();
    }

    private void ApplyAppearance()
    {
#pragma warning disable WPF0001
        var mode = SystemParameters.HighContrast ? AppAppearance.System : appearance;
        var theme = mode switch
        {
            AppAppearance.Light => ThemeMode.Light,
            AppAppearance.Dark => ThemeMode.Dark,
            _ => ThemeMode.System
        };
        if (Application.Current.ThemeMode != theme) Application.Current.ThemeMode = theme;
#pragma warning restore WPF0001
        ShowAppearance();
    }

    private void ShowAppearance()
    {
        bool dark = IsDark;
        AppearanceButton.Content = dark ? "\uE708" : "\uE706";
        string source = SystemParameters.HighContrast ? "Windows contrast theme"
            : appearance == AppAppearance.System ? "System Default" : "Manual";
        string label = $"App appearance: {(dark ? "Dark" : "Light")} ({source})";
        string help = $"Switch to {(dark ? "light" : "dark")}. Right-click, Shift-click or press Shift+Space to restore System Default.";
        if (SystemParameters.HighContrast) help += " Windows contrast takes precedence.";
        AppearanceButton.ToolTip = $"{label}\n{help}";
        AutomationProperties.SetName(AppearanceButton, label);
        AutomationProperties.SetHelpText(AppearanceButton, help);
    }
}
