using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;

namespace GroceryAgent.Web;

/// <summary>
/// Simple store adapter resolver for the web app, which only offers Whole Foods.
/// </summary>
public class WebStoreAdapterResolver : IStoreAdapterResolver
{
    private readonly IStoreAdapter _adapter;

    public WebStoreAdapterResolver(IStoreAdapter adapter)
    {
        _adapter = adapter;
    }

    public IEnumerable<string> GetStoreNames() => new[] { _adapter.StoreName };

    public IStoreAdapter GetAdapter(string storeName) => _adapter;

    public bool RequiresLogin(string storeName) => true;

    public bool HasSavedSession(string storeName) =>
        _adapter is WholeFoodsAdapter wf && wf.HasSavedSession();
}
