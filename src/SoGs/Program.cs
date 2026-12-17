using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using SoGs.Core;
using SoGs.Interop;
using SoGs.Providers;

namespace SoGs;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(a => string.Equals(a, "--diag", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(a, "--diag-raw", StringComparison.OrdinalIgnoreCase)))
        {
            if (!Console.IsOutputRedirected) AttachConsole(-1);
            bool rawDump = args.Any(a => string.Equals(a, "--diag-raw", StringComparison.OrdinalIgnoreCase));
            return RunDiag(rawDump);
        }

        try
        {
            bool demo = args.Any(a => string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase));
            string userTag = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName))[..4]);
            string mutexName = demo ? $"Local\\SoGs_Demo_{userTag}" : $"Local\\SoGs_Single_{userTag}";
            string pipeName = demo ? $"SoGs_WakeDemo_{userTag}" : $"SoGs_Wake_{userTag}";

            Mutex? mutex = null;
            bool createdNew = false;
            try
            {
                mutex = new Mutex(initiallyOwned: true, name: mutexName, out createdNew);
            }
            catch (UnauthorizedAccessException)
            {
                // Existing instance is running elevated (High IL); attempt wake and exit cleanly.
                Log.Write("Single-instance mutex owned by an elevated SoG's process; signaling and exiting.");
                SignalRunningInstance(pipeName);
                return 0;
            }

            using (mutex)
            {
                if (!createdNew)
                {
                    SignalRunningInstance(pipeName);
                    return 0;
                }

                if (!demo && UpdateService.TryApplyPendingUpdateOnStartup())
                    return 0;

                Log.Write($"SoG's v{AppPaths.AppVersion} ({AppPaths.CurrentEdition}) starting (uptime {Environment.TickCount64 / 1000}s).");

                try { System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2); } catch { }

                var app = new App();
                app.InitializeComponent();
                app.Configure(demoMode: demo, pipeName: pipeName);
                return app.Run();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Program.Main", ex);
            return 1;
        }
    }

    private static void SignalRunningInstance(string pipeName)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out);
            client.Connect(1800);
        }
        catch { }
    }

    private static int RunDiag(bool rawDump)
    {
        Console.WriteLine("=== SoG's Live Hardware Diagnostics (--diag) ===");
        var settings = Settings.Load();
        var cols = HidInventory.Scan();
        var bt = BluetoothPnp.Collect();

        Console.WriteLine(DeviceIdExporter.FormatReport(cols, bt));

        if (rawDump)
        {
            Console.WriteLine();
            Console.WriteLine("[SteelSeries Live Stress Test (10 polls)]");
            var ss = new SteelSeriesProvider();
            int ok = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 1; i <= 10; i++)
            {
                long t0 = sw.ElapsedMilliseconds;
                HidGate.BeginReadingTurn();
                var reads = ss.Discover(new ProviderReadContext { Collections = cols, Settings = settings, NowUtc = DateTime.UtcNow }).ToList();
                long dt = sw.ElapsedMilliseconds - t0;
                var summary = string.Join(", ", reads.Select(r => $"{r.HardwareId}={(r.IsConnected ? $"{r.Reading.Percent}%" : r.Reading.Kind.ToString())}"));
                if (reads.All(r => r.IsConnected)) ok++;
                Console.WriteLine($"  poll#{i:D2} ({dt,4}ms): {summary}");
            }
            Console.WriteLine($"  Result: {ok}/10 connected");
        }

        Console.WriteLine();
        Console.WriteLine("[Provider Live Readings]");

        var registry = new ProviderRegistry(new IStandaloneProvider[]
        {
            new SteelSeriesProvider(),
            new LogitechProvider(),
            new DualSenseProvider(),
            new BluetoothProvider(),
            new StandardHidBatteryProvider(),
            new XInputProvider(),
        });

        var ctx = new ProviderReadContext
        {
            Collections = cols,
            Settings = settings,
            NowUtc = DateTime.UtcNow,
        };

        var readings = registry.ReadAll(ctx);
        if (readings.Count == 0)
        {
            Console.WriteLine("- (no readings)");
        }
        else
        {
            foreach (var r in readings)
            {
                string val = r.Reading.Percent.HasValue
                    ? $"{r.Reading.Percent}%"
                    : r.Reading.Coarse.HasValue
                        ? r.Reading.Coarse.Value.ToString()
                        : r.Reading.Kind.ToString();
                string chg = r.Reading.IsFull ? " [FULL]" : r.Reading.IsCharging ? " [CHARGING]" : "";
                Console.WriteLine($"- [{r.ProviderName}] {r.DefaultName} ({r.CanonicalKey}) | {r.HardwareId} | {r.Reading.Connection} | Connected={r.IsConnected} | {val}{chg}");
            }
        }
        return 0;
    }
}
