using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace FocusApp.Service;

public static class FocusServiceHost
{
    public static bool TryRun(string[] args)
    {
        var serviceArgument = args.Any(arg => string.Equals(arg, "--service", StringComparison.OrdinalIgnoreCase));
        if (!serviceArgument && !WindowsServiceHelpers.IsWindowsService())
        {
            return false;
        }

        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddWindowsService(options => options.ServiceName = "Focus");
        builder.Services.AddHostedService<FocusServiceWorker>();
        builder.Build().Run();
        return true;
    }
}
