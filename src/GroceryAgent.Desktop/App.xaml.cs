using GroceryAgent.Agent;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Windows;

namespace GroceryAgent.Desktop;

public partial class App : Application
{
    public IServiceProvider Services { get; private set; } = null!;

    /// <summary>
    /// Store login credentials loaded from user-secrets (development) or
    /// environment variables (production). These are injected only into the
    /// store-adapter layer and are never passed to the AI orchestrator.
    /// </summary>
    public StoreCredentials StoreCredentials { get; private set; } = new();

    /// <summary>
    /// NVIDIA NIM AI settings loaded from user-secrets (development) or
    /// environment variables (production). The API key is injected only into
    /// the AI service layer — never into store adapters.
    /// </summary>
    public NimSettings NimSettings { get; private set; } = new();

    public App()
    {
        var host = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration((context, builder) =>
            {
                // Load secrets from the user-secrets store (outside the project,
                // never committed to source control).
                builder.AddUserSecrets<App>();
            })
            .ConfigureServices((context, services) =>
            {
                // Bind credentials from configuration. Example user-secrets keys:
                //   StoreCredentials:WholeFoods:Username
                //   StoreCredentials:WholeFoods:Password
                //   StoreCredentials:WholeFoods:StorageStatePath
                StoreCredentials = context.Configuration
                    .GetSection("StoreCredentials")
                    .Get<StoreCredentials>() ?? new StoreCredentials();

                // Bind NVIDIA NIM settings. Example user-secrets keys:
                //   NVIDIA:NIM:ApiKey
                //   NVIDIA:NIM:BaseUrl
                //   NVIDIA:NIM:Model
                NimSettings = context.Configuration
                    .GetSection("NVIDIA:NIM")
                    .Get<NimSettings>() ?? new NimSettings();

                services.AddScoped<ShoppingListService>();
                services.AddScoped<IAiService>(sp => new NimAiService(NimSettings));
                services.AddScoped<AgentOrchestrator>(sp =>
                    new AgentOrchestrator(
                        sp.GetRequiredService<IStoreAdapterResolver>(),
                        sp.GetRequiredService<IAiService>()));

                // Register each store adapter individually so the resolver can hand
                // the right one to the UI and the AI orchestrator. Credentials are
                // injected only into the adapter constructors, never into the AI.
                services.AddScoped<DummyStoreAdapter>();
                services.AddScoped<WholeFoodsAdapter>(sp => new WholeFoodsAdapter(StoreCredentials.WholeFoods));
                services.AddScoped<GiantEagleAdapter>(sp => new GiantEagleAdapter(StoreCredentials.GiantEagle));
                services.AddScoped<IStoreAdapterResolver>(sp => new StoreAdapterResolver(sp, StoreCredentials));
            })
            .Build();

        Services = host.Services;
    }
}
