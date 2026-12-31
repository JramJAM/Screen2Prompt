using System.Windows;

namespace ScreenshotToChat;

public partial class LicenseWindow : Window
{
    public LicenseWindow()
    {
        InitializeComponent();
        Document.Text = LicenseDocument.Text;
    }
}
