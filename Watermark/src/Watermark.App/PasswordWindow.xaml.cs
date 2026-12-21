using System.Windows;

namespace Watermark.App;

public partial class PasswordWindow : Window
{
    public string Password { get; private set; } = "";
    private readonly bool _confirm;

    public PasswordWindow(string prompt, bool confirm)
    {
        InitializeComponent();
        PromptText.Text = prompt;
        _confirm = confirm;
        PasswordBox2.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(PasswordBox1.Password))
        {
            MessageBox.Show(this, "Enter a password.", "Shamm Watermark");
            return;
        }

        if (_confirm && PasswordBox1.Password != PasswordBox2.Password)
        {
            MessageBox.Show(this, "The two passwords do not match.", "Shamm Watermark");
            return;
        }

        Password = PasswordBox1.Password;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
