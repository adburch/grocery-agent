using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using GroceryAgent.Agent;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;

namespace GroceryAgent.Desktop;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly AgentOrchestrator _orchestrator;
    private readonly ShoppingListService _shoppingListService;
    private readonly IStoreAdapterResolver _storeAdapterResolver;

    private string _errorMessage = string.Empty;
    private decimal _cartTotal;
    private ObservableCollection<ItemMatch> _matchedItems = new();
    private string _selectedStore = "Dummy Store";
    private IStoreAdapter _currentAdapter = null!;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<ItemMatch> MatchedItems
    {
        get => _matchedItems;
        set { _matchedItems = value; OnPropertyChanged(); }
    }

    public decimal CartTotal
    {
        get => _cartTotal;
        set { _cartTotal = value; OnPropertyChanged(); }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set { _errorMessage = value; OnPropertyChanged(); }
    }

    public MainWindow()
    {
        InitializeComponent();

        var app = (App)Application.Current;
        _orchestrator = app.Services.GetRequiredService<AgentOrchestrator>();
        _shoppingListService = app.Services.GetRequiredService<ShoppingListService>();
        _storeAdapterResolver = app.Services.GetRequiredService<IStoreAdapterResolver>();

        ItemsList.ItemsSource = MatchedItems;

        PopulateStoreDropdown();
    }

    private void PopulateStoreDropdown()
    {
        StoreComboBox.Items.Clear();
        foreach (var storeName in _storeAdapterResolver.GetStoreNames())
        {
            StoreComboBox.Items.Add(storeName);
        }

        // Default to the first store that doesn't require login, or the first store
        var firstStore = _storeAdapterResolver.GetStoreNames().First();
        StoreComboBox.SelectedItem = firstStore;
        _selectedStore = firstStore;
        _currentAdapter = _storeAdapterResolver.GetAdapter(firstStore);
        UpdateLoginStatus();
    }

    private void StoreComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StoreComboBox.SelectedItem is not string selectedStore)
            return;

        _selectedStore = selectedStore;
        _currentAdapter = _storeAdapterResolver.GetAdapter(selectedStore);
        StoreHeaderText.Text = $"Add items to your cart at {selectedStore}";
        UpdateLoginStatus();

        // If this store requires login and has no saved session, prompt now
        if (_storeAdapterResolver.RequiresLogin(selectedStore) &&
            !_storeAdapterResolver.HasSavedSession(selectedStore))
        {
            PromptForLogin(selectedStore);
        }
    }

    private void UpdateLoginStatus()
    {
        var requiresLogin = _storeAdapterResolver.RequiresLogin(_selectedStore);
        var hasSession = _storeAdapterResolver.HasSavedSession(_selectedStore);

        StoreLoginStatus.Text = !requiresLogin
            ? "(no login needed)"
            : hasSession ? "(session saved)" : "(login required)";
    }

    private async void PromptForLogin(string storeName)
    {
        var loginDialog = new LoginWindow(storeName);
        if (loginDialog.ShowDialog() == true)
        {
            // LoginWindow already attempted authentication and saved the session.
            UpdateLoginStatus();
        }
    }

    private async void FindItemsButton_Click(object sender, RoutedEventArgs e)
    {
        SetLoading(true);
        ErrorBorder.Visibility = Visibility.Collapsed;

        try
        {
            var items = _shoppingListService.ParseItems(ShoppingListTextBox.Text);

            if (items.Length == 0)
            {
                ShowError("Please enter at least one item.");
                return;
            }

            // If store requires login and no session, block until logged in
            if (_storeAdapterResolver.RequiresLogin(_selectedStore) &&
                !_storeAdapterResolver.HasSavedSession(_selectedStore))
            {
                ShowError($"Please log in to {_selectedStore} first.");
                return;
            }

            var response = await _orchestrator.ProcessShoppingListAsync(items, _selectedStore);

            // Check if session expired during the operation (was valid before, now cleared)
            if (_storeAdapterResolver.HasSavedSession(_selectedStore) == false)
            {
                ShowError($"Your {_selectedStore} session has expired. Please log in again.");
                PromptForLogin(_selectedStore);
                return;
            }

            MatchedItems.Clear();
            foreach (var item in response.AddedItems)
            {
                MatchedItems.Add(item);
            }
            CartTotal = response.Total;

            InputBorder.Visibility = Visibility.Collapsed;
            ResultsBorder.Visibility = Visibility.Visible;
        }
        catch (Exception)
        {
            // Do not display exception details to the user — they may contain
            // sensitive information.
            ShowError("An unexpected error occurred. Please try again.");
        }
        finally
        {
            SetLoading(false);
        }
    }

    private async void ApproveButton_Click(object sender, RoutedEventArgs e)
    {
        // Open a browser window so the user can complete checkout themselves
        try
        {
            var app = (App)Application.Current;
            var resolver = app.Services.GetRequiredService<IStoreAdapterResolver>();
            var adapter = resolver.GetAdapter(_selectedStore);

            if (adapter is GiantEagleAdapter geAdapter)
            {
                geAdapter.Headless = false;
                geAdapter.UseInstalledEdge = true;
                await geAdapter.LaunchCheckoutBrowserAsync();
            }
            else if (adapter is WholeFoodsAdapter wfAdapter)
            {
                wfAdapter.Headless = false;
                wfAdapter.UseInstalledEdge = true;
                await wfAdapter.LaunchCheckoutBrowserAsync();
            }
            else
            {
                MessageBox.Show($"Cart approved for ${CartTotal:C}!\nItems will be checked out at {_selectedStore}.",
                    "Cart Approved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception)
        {
            MessageBox.Show($"Cart approved for ${CartTotal:C}!\nPlease complete checkout at {_selectedStore}.",
                "Cart Approved", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        ResetForm();
    }

    private async void RetryButton_Click(object sender, RoutedEventArgs e)
    {
        SetLoading(true);
        ErrorBorder.Visibility = Visibility.Collapsed;

        try
        {
            // Capture current feedback from each item before retrying
            var itemsWithFeedback = MatchedItems.ToList();

            var response = await _orchestrator.RetryWithFeedbackAsync(itemsWithFeedback, _selectedStore);

            MatchedItems.Clear();
            foreach (var item in response.AddedItems)
            {
                MatchedItems.Add(item);
            }
            CartTotal = response.Total;
        }
        catch (Exception)
        {
            ShowError("An unexpected error occurred. Please try again.");
        }
        finally
        {
            SetLoading(false);
        }
    }

    private void RejectButton_Click(object sender, RoutedEventArgs e)
    {
        ResetForm();
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        ResetForm();
    }

    private async void QuantityTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox textBox || textBox.DataContext is not ItemMatch item)
            return;

        if (!int.TryParse(textBox.Text, out var newQuantity) || newQuantity < 1)
            return;

        item.Quantity = newQuantity;

        // Update Giant Eagle cart if applicable
        if (_currentAdapter is GiantEagleAdapter geAdapter)
        {
            try
            {
                await geAdapter.AddToCartAsync(item.MatchedProductId, newQuantity);
            }
            catch { /* ignore adapter errors */ }
        }

        // Recalculate total from store cart
        try
        {
            var cartSummary = await _currentAdapter.GetCartAsync();
            CartTotal = cartSummary.Total;
        }
        catch { /* ignore */ }

        ItemsList.Items.Refresh();
    }

    private async void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not ItemMatch item)
            return;

        // Remove from Giant Eagle cart
        if (_currentAdapter is GiantEagleAdapter geAdapter)
        {
            try
            {
                await geAdapter.RemoveFromCartAsync(item.MatchedProductId);
            }
            catch { /* ignore adapter errors */ }
        }

        MatchedItems.Remove(item);
        CartTotal = MatchedItems.Sum(i => i.LineTotal);
    }

    private void ResetForm()
    {
        InputBorder.Visibility = Visibility.Visible;
        ResultsBorder.Visibility = Visibility.Collapsed;
        ErrorBorder.Visibility = Visibility.Collapsed;
        LoadingBorder.Visibility = Visibility.Collapsed;
        ShoppingListTextBox.Clear();
        MatchedItems.Clear();
        CartTotal = 0;
        ErrorMessage = string.Empty;
    }

    private void SetLoading(bool loading)
    {
        LoadingBorder.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        FindItemsButton.IsEnabled = !loading;
    }

    private void ShowError(string message)
    {
        ErrorMessageText.Text = message;
        ErrorBorder.Visibility = Visibility.Visible;
        SetLoading(false);
    }

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
