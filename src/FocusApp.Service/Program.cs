using FocusApp.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;

if (!WindowsServiceHelpers.IsWindowsService() && !args.Contains("--console"))
{
    Console.WriteLine("FocusService runs in the background. Turn it on from the Focus window.");
    return;
}

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = "Focus");
builder.Services.AddHostedService<FocusServiceWorker>();
await builder.Build().RunAsync();
