using System.Windows;

namespace ScreenToPrompt;

public partial class LicenseWindow : Window
{
    public LicenseWindow()
    {
        InitializeComponent();
        Document.Text = LicenseDocument.Text;
    }
}
