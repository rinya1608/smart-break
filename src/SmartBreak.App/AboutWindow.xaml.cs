using System.Windows;
using static SmartBreak.App.AppText;

namespace SmartBreak.App;

public partial class AboutWindow : Window
{
    internal AboutWindow()
    {
        InitializeComponent();
        UpdateLanguage();
    }

    internal void UpdateLanguage()
    {
        var version = typeof(AboutWindow).Assembly.GetName().Version;
        VersionText.Text = FormatText("AboutVersion", version?.ToString(3));
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Close();
}
