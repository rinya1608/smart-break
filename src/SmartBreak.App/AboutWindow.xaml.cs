using System.Windows;

namespace SmartBreak.App;

public partial class AboutWindow : Window
{
    internal AboutWindow()
    {
        InitializeComponent();
        var version = typeof(AboutWindow).Assembly.GetName().Version;
        VersionText.Text = $"Версия {version?.ToString(3)}";
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Close();
}
