namespace GroceryAgent.Contracts;

/// <summary>
/// Strongly-typed binding for NVIDIA NIM AI configuration.
/// The API key is read from user-secrets (development) or environment variables
/// (production) and is injected only into the AI service layer — never into
/// store adapters, never logged, never committed.
/// </summary>
public sealed class NimSettings
{
    /// <summary>
    /// NVIDIA NIM API key. Required for AI intent parsing.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Base URL for the NVIDIA NIM API endpoint.
    /// </summary>
    public string? BaseUrl { get; set; } = "https://integrate.api.nvidia.com/v1";

    /// <summary>
    /// Model to use for chat/completions.
    /// </summary>
    public string? Model { get; set; } = "meta/llama-3.1-8b-instruct";
}
