namespace GroceryAgent.Contracts;

/// <summary>
/// Resolves store adapters by name. The AI orchestrator uses this to get the
/// adapter for the user's selected store. Credentials never reach the AI layer.
/// </summary>
public interface IStoreAdapterResolver
{
    IEnumerable<string> GetStoreNames();
    IStoreAdapter GetAdapter(string storeName);
    bool RequiresLogin(string storeName);
    bool HasSavedSession(string storeName);
}
