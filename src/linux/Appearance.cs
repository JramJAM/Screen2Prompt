using Gtk;

namespace JAMScreen2Prompt;

internal sealed class Appearance : IDisposable
{
    private const string Theme = "gtk-theme-name", PreferDark = "gtk-application-prefer-dark-theme";
    private readonly Settings settings = Settings.Default;
    private readonly GLib.Settings? desktop;
    private readonly Action<AppAppearance> save;
    private readonly Image icon = new();
    private CssProvider? fallback;
    private bool updating;
    internal Button Toggle { get; } = new() { Valign = Align.Center, AlwaysShowImage = true };
    internal AppAppearance Choice { get; private set; }
    internal bool Dark { get; private set; }

    internal Appearance(AppAppearance choice, Action<AppAppearance> save)
    {
        Choice = choice;
        this.save = save;
        Toggle.Image = icon;
        Toggle.Clicked += (_, _) => Switch(Gtk.Global.GetCurrentEventState(out var state) &&
            state.HasFlag(Gdk.ModifierType.ShiftMask));
        Toggle.ButtonPressEvent += OnPress;
        Toggle.KeyPressEvent += OnKey;
        const string schema = "org.gnome.desktop.interface";
        // GtkSharp 3 does not expose the newer GSettingsSchemaSource API.
#pragma warning disable CS0612
        if (GLib.Settings.ListSchemas().Contains(schema))
        {
            var preferences = new GLib.Settings(schema);
            if (preferences.ListKeys().Contains("color-scheme"))
            {
                desktop = preferences;
                desktop.Changed += DesktopChanged;
            }
            else preferences.Dispose();
        }
#pragma warning restore CS0612
        settings.AddNotification(Theme, SettingsChanged);
        settings.AddNotification(PreferDark, SettingsChanged);
        Update();
    }

    [GLib.ConnectBefore]
    private void OnPress(object sender, ButtonPressEventArgs args)
    {
        if (args.Event.Button != 3) return;
        args.RetVal = true;
        Switch(true);
    }

    [GLib.ConnectBefore]
    private void OnKey(object sender, KeyPressEventArgs args)
    {
        if (args.Event.Key != Gdk.Key.space || !args.Event.State.HasFlag(Gdk.ModifierType.ShiftMask)) return;
        args.RetVal = true;
        Switch(true);
    }

    internal void Switch(bool system)
    {
        Choice = system ? AppAppearance.System : Dark ? AppAppearance.Light : AppAppearance.Dark;
        Update();
        save(Choice);
    }

    private void DesktopChanged(object sender, GLib.ChangedArgs args)
    {
        if (args.Key == "color-scheme") Update();
    }

    private void SettingsChanged(object sender, GLib.NotifyArgs args)
    {
        if (!updating) Update();
    }

    private static bool IsDark()
    {
        using var sample = new Label("");
        var style = sample.StyleContext;
        if (style.LookupColor("theme_base_color", out var color) || style.LookupColor("theme_bg_color", out color))
            return .299 * color.Red + .587 * color.Green + .114 * color.Blue < .5;
        color = style.GetColor(StateFlags.Normal);
        return .299 * color.Red + .587 * color.Green + .114 * color.Blue >= .5;
    }

    private void Update()
    {
        updating = true;
        try
        {
            ClearFallback();
            bool contrast = settings.ThemeName?.Contains("HighContrast", StringComparison.OrdinalIgnoreCase) == true;
            bool? requested = Choice switch
            {
                AppAppearance.Light => false,
                AppAppearance.Dark => true,
                _ => desktop?.GetString("color-scheme") switch
                {
                    "prefer-dark" => true,
                    "prefer-light" => false,
                    _ => null
                }
            };
            if (contrast || requested == null) settings.ResetProperty(PreferDark);
            else if (settings.ApplicationPreferDarkTheme != requested.Value)
                settings.ApplicationPreferDarkTheme = requested.Value;
            Dark = IsDark();
            // A fixed theme such as Adwaita-dark may have no light variant.
            if (!contrast && Choice != AppAppearance.System && requested != Dark)
            {
                fallback = CssProvider.GetNamed("Adwaita", requested == true ? "dark" : null);
                StyleContext.AddProviderForScreen(Toggle.Screen, fallback, 401);
                Dark = IsDark();
            }
            icon.SetFromIconName(Dark ? "weather-clear-night-symbolic" : "weather-clear-symbolic", IconSize.LargeToolbar);
            string source = contrast ? "system high contrast" : Choice == AppAppearance.System ? "System Default" : "app preference";
            string state = $"{(Dark ? "Dark" : "Light")} mode ({source})";
            Toggle.Accessible.Name = $"App appearance, {state}";
            Toggle.TooltipText = $"{state}. Switch to {(Dark ? "light" : "dark")} mode. " +
                "Right-click, Shift-click or press Shift+Space to restore System Default." +
                (contrast ? " High contrast takes priority." : "");
            Toggle.Accessible.Description = Toggle.TooltipText;
        }
        finally { updating = false; }
    }

    private void ClearFallback()
    {
        if (fallback == null) return;
        StyleContext.RemoveProviderForScreen(Toggle.Screen, fallback);
        fallback = null;
    }

    public void Dispose()
    {
        settings.RemoveNotification(Theme, SettingsChanged);
        settings.RemoveNotification(PreferDark, SettingsChanged);
        if (desktop != null)
        {
            desktop.Changed -= DesktopChanged;
            desktop.Dispose();
        }
        ClearFallback();
        settings.ResetProperty(PreferDark);
    }
}
