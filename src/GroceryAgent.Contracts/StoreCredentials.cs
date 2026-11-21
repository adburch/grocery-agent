namespace GroceryAgent.Contracts;

/// <summary>
/// Strongly-typed binding for store login credentials and session state.
/// These values are read from user-secrets (development) or environment variables
/// (production) and are never sent to the AI model.
/// </summary>
public sealed class StoreCredentials
{
    public WholeFoodsCredentials WholeFoods { get; set; } = new();
    public GiantEagleCredentials GiantEagle { get; set; } = new();
}

public sealed class WholeFoodsCredentials
{
    public string? Username { get; set; }
    public string? Password { get; set; }
    /// <summary>
    /// Path to a Playwright storage-state JSON file (cookies + localStorage) for
    /// a previously authenticated session. Reusing this avoids re-entering the
    /// password on every run.
    /// </summary>
    public string? StorageStatePath { get; set; }
}

public sealed class GiantEagleCredentials
{
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? StorageStatePath { get; set; }
}
