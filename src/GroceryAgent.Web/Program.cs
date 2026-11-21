using GroceryAgent.Contracts;
using GroceryAgent.Web;
using GroceryAgent.Web.Components;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Load store credentials from user-secrets (development) or environment variables
// (production). They are bound here and injected only into the store-adapter layer,
// never into the AI orchestrator.
builder.Configuration.AddUserSecrets<Program>();
var storeCredentials = builder.Configuration
    .GetSection("StoreCredentials")
    .Get<StoreCredentials>() ?? new StoreCredentials();

// Load NVIDIA NIM AI settings from user-secrets (development) or environment
// variables (production). The API key is injected only into the AI service layer.
var nimSettings = builder.Configuration
    .GetSection("NVIDIA:NIM")
    .Get<NimSettings>() ?? new NimSettings();

// Configure Serilog
builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Register application services
builder.Services.AddScoped<GroceryAgent.Agent.ShoppingListService>();
builder.Services.AddScoped<IAiService>(sp => new GroceryAgent.Agent.NimAiService(nimSettings));
builder.Services.AddScoped<GroceryAgent.Contracts.IStoreAdapter>(sp =>
    new GroceryAgent.StoreAdapters.WholeFoodsAdapter(storeCredentials.WholeFoods));

// Simple resolver for the web app (only Whole Foods adapter available)
builder.Services.AddScoped<GroceryAgent.Contracts.IStoreAdapterResolver>(sp =>
    new WebStoreAdapterResolver(
        sp.GetRequiredService<GroceryAgent.Contracts.IStoreAdapter>()));

builder.Services.AddScoped<GroceryAgent.Agent.AgentOrchestrator>(sp =>
    new GroceryAgent.Agent.AgentOrchestrator(
        sp.GetRequiredService<GroceryAgent.Contracts.IStoreAdapterResolver>(),
        sp.GetRequiredService<IAiService>()));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();


app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
