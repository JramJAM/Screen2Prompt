using System.Windows;

namespace ScreenToBotCheck;

public partial class LicenseWindow : Window
{
    public LicenseWindow()
    {
        InitializeComponent();
        Document.Text = LicenseDocument.Text;
    }
}
