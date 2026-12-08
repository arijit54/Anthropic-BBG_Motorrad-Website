using BBG.Web.UI;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The website only ever talks to the API gateway, never to individual services.
var gateway = builder.Configuration["GatewayUrl"] ?? builder.HostEnvironment.BaseAddress;
builder.Services.AddBbgUiForBrowser(new Uri(gateway));
builder.Services.Configure<ClubInfo>(builder.Configuration.GetSection("Club"));
builder.Services.Configure<AccountEmailsOption>(builder.Configuration.GetSection("AccountEmails"));
builder.Services.Configure<BBG.Web.UI.Apps.AppDownloadOption>(builder.Configuration.GetSection("AppDownload"));

await builder.Build().RunAsync();
