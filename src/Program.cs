using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenToPrompt;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        bool manual = args is ["--manual"];
        bool isolated = manual || args is ["--smoke"];
        string folder = isolated ? Directory.CreateTempSubdirectory("ScreenToPrompt-").FullName
            : Preferences.DataFolder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        using var instance = new Mutex(true, isolated ? null : @"Local\ScreenToPrompt.Main", out bool created);
        if (!created) return 0;
#pragma warning disable WPF0001 // WPF Fluent resources follow the Windows theme at runtime.
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose, ThemeMode = ThemeMode.System };
#pragma warning restore WPF0001
        var window = new MainWindow(folder, isolated, manual);
        app.MainWindow = window;
        if (isolated)
        {
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -8000;
            window.Top = 0;
            window.ContentRendered += async (_, _) =>
            {
                int result = 1;
                try
                {
                    await Task.Delay(500);
                    if (manual)
                    {
                        var dpi = VisualTreeHelper.GetDpi(window);
                        var content = (FrameworkElement)window.Content;
                        var bitmap = new RenderTargetBitmap((int)(content.ActualWidth * dpi.DpiScaleX),
                            (int)(content.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                        var visual = new DrawingVisual();
                        using (var dc = visual.RenderOpen())
                        {
                            var rect = new Rect(content.RenderSize);
                            dc.DrawRectangle((Brush)window.FindResource("ApplicationBackgroundBrush"), null, rect);
                            dc.DrawRectangle(new VisualBrush(content) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = rect }, null, rect);
                        }
                        bitmap.Render(visual);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var output = File.Create("setup.png");
                        encoder.Save(output);
                    }
                    else
                    {
                        if (window.Title != "Screen to Prompt" || window.DestinationPicker.SelectedIndex != 0 || window.DestinationPicker.Items.Count < 2 ||
                            AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name?.StartsWith("Microsoft.Web.WebView2", StringComparison.Ordinal) == true))
                            throw new InvalidDataException();
                        window.DestinationPicker.SelectedIndex = 1;
                        if (!window.TargetDescription.Text.Contains("separate sign-in", StringComparison.Ordinal)) throw new InvalidDataException();
                        if (window.DestinationPicker.Items.Count == 3)
                        {
                            window.DestinationPicker.SelectedIndex = 2;
                            if (!window.TargetDescription.Text.Contains("ChatGPT mode", StringComparison.Ordinal) ||
                                !Equals(window.Send.Content, "Select area and send")) throw new InvalidDataException();
                        }
                        window.DestinationPicker.SelectedIndex = 0;
                        using var script = typeof(Program).Assembly.GetManifestResourceStream("ScreenToPrompt.Composer.js")
                            ?? throw new InvalidDataException();
                        bool verified = false;
                        string packaged = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "LICENSE"));
                        _ = window.Dispatcher.InvokeAsync(() =>
                        {
                            var dialog = window.OwnedWindows.OfType<LicenseWindow>().Single();
                            verified = dialog.IsVisible && dialog.Document.IsReadOnly &&
                                dialog.Document.Text.ReplaceLineEndings() == packaged.ReplaceLineEndings();
                            dialog.Close();
                        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        window.CheckLicenseGesture();
                        if (!verified) throw new InvalidDataException();
                        if (window.Prompt.Text != Preferences.DefaultPrompt || !window.Send.IsEnabled ||
                            !Equals(window.Send.Content, "Select area and send") || !window.Shortcut.Text.Contains("3 seconds"))
                            throw new InvalidDataException();
                        window.Prompt.Clear();
                        if (window.Send.IsEnabled) throw new InvalidDataException();
                    }
                    result = 0;
                }
                catch { result = 1; }
                finally { app.Shutdown(result); }
            };
        }
        int code = app.Run(window);
        if (isolated) Directory.Delete(folder);
        return code;
    }
}
