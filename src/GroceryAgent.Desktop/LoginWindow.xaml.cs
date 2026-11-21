using Microsoft.Extensions.DependencyInjection;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace GroceryAgent.Desktop;

public partial class LoginWindow : Window, INotifyPropertyChanged
{
    private string _storeName = string.Empty;
    private string _statusMessage = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string StoreName
    {
        get => _storeName;
        set { _storeName = value; OnPropertyChanged(); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set { _statusMessage = value; OnPropertyChanged(); }
    }

    public string Username => UsernameTextBox.Text;
    public string Password => PasswordBox.Password;

    public LoginWindow(string storeName)
    {
        InitializeComponent();
        StoreName = storeName;
        DataContext = this;
    }

    private async void LoginButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password))
        {
            StatusMessage = "Please enter both username and password.";
            return;
        }

        LoginButton.IsEnabled = false;
        StatusMessage = "Logging in...";

        try
        {
            var app = (App)Application.Current;
            var resolver = app.Services.GetRequiredService<IStoreAdapterResolver>();
            var adapter = resolver.GetAdapter(StoreName);

            // Cast to the concrete adapter to pass credentials for this one-time login.
            // The credentials are not stored — only the resulting session is saved.
            switch (StoreName)
            {
                case "Whole Foods":
                    {
                        var wfAdapter = (WholeFoodsAdapter)adapter;
                        await wfAdapter.LoginWithCredentialsAsync(Username, Password);
                        break;
                    }
                case "Giant Eagle":
                    {
                        var geAdapter = (GiantEagleAdapter)adapter;
                        await geAdapter.LoginWithCredentialsAsync(Username, Password);
                        break;
                    }
            }

            DialogResult = true;
            Close();
        }
        catch (Exception)
        {
            // Do not display exception details to the user — they may contain
            // sensitive information (e.g., connection strings, internal URLs).
            StatusMessage = "Login failed. Please check your credentials and try again.";
            LoginButton.IsEnabled = true;
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
