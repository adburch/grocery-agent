using Microsoft.Extensions.DependencyInjection;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;

namespace GroceryAgent.Desktop;

public partial class LoginWindow : Window, INotifyPropertyChanged
{
    private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "gianteagle-login-debug.log");

    private string _storeName = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _browserLaunched = false;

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
        try
        {
            InitializeComponent();
            StoreName = storeName;
            DataContext = this;

            bool isManualLoginStore = storeName is "Giant Eagle" or "Whole Foods";

            ManualLoginPanel.Visibility = isManualLoginStore ? Visibility.Visible : Visibility.Collapsed;
            CredentialLoginPanel.Visibility = isManualLoginStore ? Visibility.Collapsed : Visibility.Visible;
            SaveSessionButton.Visibility = Visibility.Collapsed;

            if (isManualLoginStore)
            {
                LoginButton.Visibility = Visibility.Collapsed;
            }

            Log($"LoginWindow created for {storeName}. ManualLoginPanel={ManualLoginPanel.Visibility}, CredentialLoginPanel={CredentialLoginPanel.Visibility}, SaveSessionButton={SaveSessionButton.Visibility}, LoginButton={LoginButton.Visibility}, CancelButton={CancelButton.Visibility}");
        }
        catch (Exception ex)
        {
            Log($"LoginWindow constructor error: {ex}");
            throw;
        }
    }

    private static void Log(string message)
    {
#if DEBUG
        try
        {
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch { /* ignore */ }
#endif
    }

    private async void LaunchBrowserButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Log("LaunchBrowserButton_Click started");
            var app = (App)Application.Current;
            var resolver = app.Services.GetRequiredService<IStoreAdapterResolver>();
            var adapter = resolver.GetAdapter(StoreName);

            // Configure for visible Edge browser
            if (adapter is GiantEagleAdapter geAdapter)
            {
                geAdapter.Headless = false;
                geAdapter.UseInstalledEdge = true;
            }
            else if (adapter is WholeFoodsAdapter wfAdapter)
            {
                wfAdapter.Headless = false;
                wfAdapter.UseInstalledEdge = true;
            }

            StatusMessage = "Opening browser...";
            Log("Calling LaunchLoginBrowserAsync");
            if (adapter is GiantEagleAdapter ge)
            {
                await ge.LaunchLoginBrowserAsync();
            }
            else if (adapter is WholeFoodsAdapter wf)
            {
                await wf.LaunchLoginBrowserAsync();
            }

            StatusMessage = "Browser opened. Please log in manually, then click 'Save Session'.";
            SaveSessionButton.Visibility = Visibility.Visible;
            LaunchBrowserButton.IsEnabled = false;
            _browserLaunched = true;
            Log($"After click: SaveSessionButton={SaveSessionButton.Visibility}, LaunchBrowserButton={LaunchBrowserButton.IsEnabled}, StatusText={StatusText.Text}");
            this.UpdateLayout();
        }
        catch (Exception ex)
        {
            Log($"LaunchBrowserButton_Click error: {ex}");
            StatusMessage = "Failed to open browser. Please try again.";
        }
    }

    private async void SaveSessionButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Log("SaveSessionButton_Click started");
            var app = (App)Application.Current;
            var resolver = app.Services.GetRequiredService<IStoreAdapterResolver>();
            var adapter = resolver.GetAdapter(StoreName);

            bool saved;
            if (adapter is GiantEagleAdapter geAdapter)
            {
                saved = await geAdapter.SaveSessionAsync();
            }
            else if (adapter is WholeFoodsAdapter wfAdapter)
            {
                saved = await wfAdapter.SaveSessionAsync();
            }
            else
            {
                saved = false;
            }

            Log($"SaveSessionAsync result: {saved}");

            if (saved)
            {
                StatusMessage = "Session saved successfully!";

                // Close the browser after saving the session
                try
                {
                    if (adapter is GiantEagleAdapter geClose)
                    {
                        await geClose.CloseBrowserAsync();
                    }
                    else if (adapter is WholeFoodsAdapter wfClose)
                    {
                        await wfClose.CloseBrowserAsync();
                    }
                }
                catch { /* ignore close errors */ }

                DialogResult = true;
                Close();
            }
            else
            {
                StatusMessage = "Failed to save session. Make sure you're logged in and try again.";
            }
        }
        catch (Exception ex)
        {
            Log($"SaveSessionButton_Click error: {ex}");
            StatusMessage = "Failed to save session. Please try again.";
        }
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
            StatusMessage = "Login failed. Please check your credentials and try again.";
            LoginButton.IsEnabled = true;
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        // If a browser was launched for manual login, close it so we don't leak
        // an Edge process when the user cancels.
        if (_browserLaunched)
        {
            try
            {
                var app = (App)Application.Current;
                var resolver = app.Services.GetRequiredService<IStoreAdapterResolver>();
                var adapter = resolver.GetAdapter(StoreName);

                if (adapter is GiantEagleAdapter geClose)
                {
                    geClose.CloseBrowserAsync().GetAwaiter().GetResult();
                }
                else if (adapter is WholeFoodsAdapter wfClose)
                {
                    wfClose.CloseBrowserAsync().GetAwaiter().GetResult();
                }
            }
            catch { /* ignore close errors */ }
        }

        DialogResult = false;
        Close();
    }

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}