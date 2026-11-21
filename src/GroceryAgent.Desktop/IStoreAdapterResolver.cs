using System.IO;
using Microsoft.Extensions.DependencyInjection;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;

namespace GroceryAgent.Desktop;

public class StoreAdapterResolver : IStoreAdapterResolver
{
    private readonly IServiceProvider _serviceProvider;
    private readonly StoreCredentials _credentials;

    public StoreAdapterResolver(IServiceProvider serviceProvider, StoreCredentials credentials)
    {
        _serviceProvider = serviceProvider;
        _credentials = credentials;
    }

    public IEnumerable<string> GetStoreNames()
    {
        yield return "Dummy Store";
        yield return "Whole Foods";
        yield return "Giant Eagle";
    }

    public IStoreAdapter GetAdapter(string storeName) => storeName switch
    {
        "Dummy Store" => _serviceProvider.GetRequiredService<DummyStoreAdapter>(),
        "Whole Foods" => _serviceProvider.GetRequiredService<WholeFoodsAdapter>(),
        "Giant Eagle" => _serviceProvider.GetRequiredService<GiantEagleAdapter>(),
        _ => throw new ArgumentException($"Unknown store: {storeName}")
    };

    public bool RequiresLogin(string storeName) => storeName switch
    {
        "Whole Foods" => true,
        "Giant Eagle" => true,
        _ => false
    };

    public bool HasSavedSession(string storeName)
    {
        var path = storeName switch
        {
            "Whole Foods" => _credentials.WholeFoods.StorageStatePath,
            "Giant Eagle" => _credentials.GiantEagle.StorageStatePath,
            _ => null
        };
        return !string.IsNullOrEmpty(path) && File.Exists(path);
    }
}
