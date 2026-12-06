using ChatBlazor.Web;
using ChatBlazor.Web.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MudBlazor;
using MudBlazor.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? "https://localhost:7100";

builder.Services.AddMudServices(config =>
{
    config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
    config.SnackbarConfiguration.PreventDuplicates = true;
    config.SnackbarConfiguration.VisibleStateDuration = 4000;
});

builder.Services.AddAuthorizationCore();

builder.Services.AddSingleton<TokenStore>();
builder.Services.AddSingleton(sp =>
    new TokenRefreshService(sp.GetRequiredService<TokenStore>(), apiBaseUrl));

builder.Services.AddSingleton<JwtAuthStateProvider>();
builder.Services.AddSingleton<AuthenticationStateProvider>(sp =>
    sp.GetRequiredService<JwtAuthStateProvider>());

builder.Services.AddSingleton(sp =>
{
    var handler = new AuthMessageHandler(
        sp.GetRequiredService<TokenStore>(),
        sp.GetRequiredService<TokenRefreshService>())
    {
        InnerHandler = new HttpClientHandler()
    };

    return new HttpClient(handler)
    {
        BaseAddress = new Uri(apiBaseUrl)
    };
});

builder.Services.AddSingleton<ChatApiClient>();
builder.Services.AddSingleton(sp =>
    new ChatHubClient(
        sp.GetRequiredService<TokenStore>(),
        sp.GetRequiredService<TokenRefreshService>(),
        apiBaseUrl));

await builder.Build().RunAsync();
