using GroceryAgent.Agent;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Windows;

namespace GroceryAgent.Desktop;

public partial class App : Application
{
    public IServiceProvider Services { get; private set; } = null!;

    public App()
    {
        var host = Host.CreateDefaultBuilder()
            .ConfigureServices((context, services) =>
            {
                services.AddScoped<ShoppingListService>();
                services.AddScoped<IStoreAdapter, DummyStoreAdapter>();
                services.AddScoped<AgentOrchestrator>();
            })
            .Build();

        Services = host.Services;
    }
}
