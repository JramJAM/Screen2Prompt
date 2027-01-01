using System.Windows;

namespace JAMScreen2Prompt;

public partial class LicenseWindow : Window
{
    public LicenseWindow()
    {
        InitializeComponent();
        Document.Text = LicenseDocument.Text;
    }
}
