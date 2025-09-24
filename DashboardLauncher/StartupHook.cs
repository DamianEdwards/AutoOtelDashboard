using System.Diagnostics;
using System.Reflection;

internal class StartupHook
{
    public static void Initialize()
    {
        var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        if (!string.Equals("Development", environmentName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Locate the path to the dashboard executable
        // HACK: This is a hardcoded path for demo purposes only, the executable should be located dynamically based on the package location.
        //       e.g. There's an MSBuild property added to the project file that contains the path to the executable.
        var dashboardExecutablePath = "D:\\packages\\nuget\\aspire.dashboard.sdk.win-x64\\9.4.2\\tools\\Aspire.Dashboard.exe";

        if (!File.Exists(dashboardExecutablePath))
        {
            Console.WriteLine($"[OpenTelemetry Dashboard]: Dashboard executable not found at {dashboardExecutablePath}");
            return;
        }

        var otlpEndpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
        if (string.IsNullOrEmpty(otlpEndpoint))
        {
            otlpEndpoint = "http://localhost:18889";
            Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", otlpEndpoint);
        }
        var otlpApiKey = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_API_KEY");
        if (string.IsNullOrEmpty(otlpApiKey))
        {
            otlpApiKey = Guid.NewGuid().ToString("N");
        }
        Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_HEADERS", $"x-otlp-api-key={otlpApiKey}");
        Environment.SetEnvironmentVariable("OTEL_METRIC_EXPORT_INTERVAL", "1000");
        var appName = Assembly.GetEntryAssembly()?.GetName().Name;
        if (appName?.LastIndexOf('.') is > 0 and var i)
        {
            appName = appName[(i + 1)..];
        }
        Environment.SetEnvironmentVariable("OTEL_SERVICE_NAME", appName);
        Environment.SetEnvironmentVariable("OTEL_TRACES_SAMPLER", "always_on");
        Environment.SetEnvironmentVariable("OTEL_METRICS_EXPORT_INTERVAL", "1000");

        var dashboardUrl = Environment.GetEnvironmentVariable("OTEL_DASHBOARD_URL") ?? "https://localhost:18888";

        // Check if the dashboard is already running by checking if the port is in use
        // HACK: Racy, in reality the dashboard process should be launched & tracked by VS
        var uri = new Uri(dashboardUrl);
        var portInUse = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties()
            .GetActiveTcpListeners()
            .Any(x => x.Port == uri.Port);
        if (portInUse)
        {
            Console.WriteLine($"[OpenTelemetry Dashboard]: Dashboard is already running at {dashboardUrl}");
            return;
        }

        var processStartInfo = new ProcessStartInfo
        {
            FileName = dashboardExecutablePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(dashboardExecutablePath) ?? Environment.CurrentDirectory
        };

        var dashboardAuthToken = Environment.GetEnvironmentVariable("OTEL_DASHBOARD_AUTH_TOKEN") ?? Guid.NewGuid().ToString("N");

        processStartInfo.Environment.Add("ASPNETCORE_URLS", dashboardUrl);
        processStartInfo.Environment.Add("ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL", otlpEndpoint);
        processStartInfo.Environment.Add("DASHBOARD__OTLP__AUTHMODE", "ApiKey");
        processStartInfo.Environment.Add("DASHBOARD__OTLP__PRIMARYAPIKEY", otlpApiKey);
        processStartInfo.Environment.Add("Dashboard__Frontend__AuthMode", "BrowserToken");
        processStartInfo.Environment.Add("Dashboard__Frontend__BrowserToken", dashboardAuthToken);
        processStartInfo.Environment.Remove("ASPNETCORE_ENVIRONMENT");
        processStartInfo.Environment.Remove("DOTNET_STARTUP_HOOKS");

        var dashboardProcess = new Process { StartInfo = processStartInfo };
        dashboardProcess.OutputDataReceived += (sender, args) =>
        {
            if (args.Data?.Contains(dashboardUrl) == true)
            {
                Console.WriteLine($"[OpenTelemetry Dashboard]: {args.Data}");
                Console.WriteLine();
            }
        };
        dashboardProcess.ErrorDataReceived += (sender, args) =>
        {
            if (!string.IsNullOrEmpty(args.Data))
            {
                //Console.WriteLine($"[OpenTelemetry Dashboard Error]: {args.Data}");
            }
        };

        dashboardProcess.Start();
        dashboardProcess.BeginOutputReadLine();
        dashboardProcess.BeginErrorReadLine();
    }
}
