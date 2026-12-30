using AklatKamay.Client;
using AklatKamay.Client.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// ApiBaseUrl is only needed when the client is hosted apart from the API.
var apiBase = builder.Configuration["ApiBaseUrl"];
var settings = new ClientSettings(
    new Uri(string.IsNullOrWhiteSpace(apiBase) ? builder.HostEnvironment.BaseAddress : apiBase.TrimEnd('/') + "/"),
    builder.Configuration["Web3Forms:AccessKey"] ?? "");

builder.Services.AddClientServices(settings);

await builder.Build().RunAsync();
