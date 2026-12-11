using Gizmo.UI;
using Gizmo.Web.Api.Clients.Builder;
using Gizmo.Web.Api.Kiosk.Clients;
using Gizmo.Web.Kiosk.Configuration;
using Gizmo.Web.Kiosk.Services;
using Gizmo.Web.Kiosk.ViewServices;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.Options;
using System.Reflection;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Gizmo.Web.Kiosk.App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.Configure<KioskOptions>(builder.Configuration.GetSection("Kiosk"));

static void httpClientConfig(IServiceProvider sp, HttpClient client)
{
    var options = sp.GetRequiredService<IOptions<KioskOptions>>().Value;

    var baseUrl = string.IsNullOrWhiteSpace(options.ServerUrl)
        ? sp.GetRequiredService<NavigationManager>().BaseUri
        : options.ServerUrl.TrimEnd('/') + "/";

    client.BaseAddress = new Uri(baseUrl);
}

// The kiosk key from the start url is kept in memory and sent in the kiosk key header
builder.Services.AddSingleton<KioskKeyProvider>();
builder.Services.AddSingleton<IKioskKeyProvider>(sp => sp.GetRequiredService<KioskKeyProvider>());
builder.Services.AddTransient<KioskKeyDelegatingHandler>();

builder.Services.AddSecureWebApiClients("GizmoKiosk", httpClientConfig)
    .WithMessagePackSerialization()
    .WithMessageHandler<KioskKeyDelegatingHandler>();

builder.Services.AddUnsecureWebApiClients("GizmoKioskUnsecured", httpClientConfig)
    .WithMessagePackSerialization();

builder.Services.AddLocalization();

var assembly = Assembly.GetExecutingAssembly();
builder.Services.AddUIServices();
builder.Services.AddViewStates(assembly);
builder.Services.AddViewServices(assembly);

// Card numbers from every input source, read only while the queue module runs
builder.Services.AddSingleton<KioskCardReader>();

// Modules started by the kiosk shell
builder.Services.AddSingleton<IKioskModuleService>(sp => sp.GetRequiredService<HostStatusViewService>());
builder.Services.AddSingleton<IKioskModuleService>(sp => sp.GetRequiredService<QueueViewService>());

await builder.Build().RunAsync();
