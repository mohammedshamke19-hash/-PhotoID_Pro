using System;
using System.Windows;

namespace UI_WPF
{
    public partial class PasswordPromptWindow : Window
    {
        private readonly bool _requireConfirmation;

        public string Password { get; private set; } = string.Empty;

        public PasswordPromptWindow(string title, string prompt, bool requireConfirmation)
        {
            InitializeComponent();
            Title = title;
            PromptText.Text = prompt;
            _requireConfirmation = requireConfirmation;
            ConfirmPanel.Visibility = requireConfirmation ? Visibility.Visible : Visibility.Collapsed;
            PasswordBox.Focus();
        }

        public static bool TryPrompt(Window? owner, string title, string prompt, bool requireConfirmation, out string password)
        {
            var dialog = new PasswordPromptWindow(title, prompt, requireConfirmation)
            {
                Owner = owner
            };

            var result = dialog.ShowDialog();
            if (result == true)
            {
                password = dialog.Password;
                return true;
            }

            password = string.Empty;
            return false;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            var primary = PasswordBox.Password;
            if (string.IsNullOrWhiteSpace(primary))
            {
                MessageBox.Show("Password is required.", "Password", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (_requireConfirmation)
            {
                var confirm = ConfirmBox.Password;
                if (!string.Equals(primary, confirm, StringComparison.Ordinal))
                {
                    MessageBox.Show("Passwords do not match.", "Password", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            Password = primary;
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
