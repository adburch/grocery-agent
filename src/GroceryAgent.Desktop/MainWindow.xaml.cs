using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using GroceryAgent.Agent;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;

namespace GroceryAgent.Desktop;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly AgentOrchestrator _orchestrator;
    private readonly ShoppingListService _shoppingListService;
    private readonly IStoreAdapter _storeAdapter;

    private string _errorMessage = string.Empty;
    private decimal _cartTotal;
    private ObservableCollection<ItemMatch> _matchedItems = new();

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
        _storeAdapter = app.Services.GetRequiredService<IStoreAdapter>();

        ItemsList.ItemsSource = MatchedItems;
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

            var store = ((ComboBoxItem)StoreComboBox.SelectedItem)!.Content as string ?? "Whole Foods";
            StoreHeaderText.Text = $"Add items to your cart at {store}";

            var response = await _orchestrator.ProcessShoppingListAsync(items, store);

            MatchedItems.Clear();
            foreach (var item in response.AddedItems)
            {
                MatchedItems.Add(item);
            }
            CartTotal = response.Total;

            InputBorder.Visibility = Visibility.Collapsed;
            ResultsBorder.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            SetLoading(false);
        }
    }

    private void ApproveButton_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show($"Cart approved for ${CartTotal:C}!\nItems will be checked out at {((ComboBoxItem)StoreComboBox.SelectedItem)!.Content}.",
            "Cart Approved", MessageBoxButton.OK, MessageBoxImage.Information);

        ResetForm();
    }

    private void RejectButton_Click(object sender, RoutedEventArgs e)
    {
        ResetForm();
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        ResetForm();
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
