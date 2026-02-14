using System;
using System.IO;
using Serilog;

namespace UI_WPF.Services
{
    public static class AppLogger
    {
        public static void Initialize()
        {
            string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string logFolder = Path.Combine(appDataPath, "PhotoID_Pro", "logs");
            
            // Ensure folder exists
            Directory.CreateDirectory(logFolder);

            string logTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}";

            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Debug()
                .WriteTo.File(
                    path: Path.Combine(logFolder, "log-.txt"),
                    rollingInterval: RollingInterval.Day,
                    outputTemplate: logTemplate,
                    retainedFileCountLimit: 14)
                .CreateLogger();

            Log.Information("Application Startup: Logging Initialized.");
        }

        public static void Shutdown()
        {
            Log.Information("Application Shutdown.");
            Log.CloseAndFlush();
        }
    }
}
