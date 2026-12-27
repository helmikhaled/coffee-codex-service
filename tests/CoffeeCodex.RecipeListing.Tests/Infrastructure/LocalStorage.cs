using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>One local copy of Azure Storage for the whole test run. It keeps nothing on disk and stops with the tests.</summary>
internal static class LocalStorage
{
    /// <summary>The fixed name and key that every copy of Azurite has. They open nothing else.</summary>
    private const string Account = "devstoreaccount1";
    private const string Key = "Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==";

    private static readonly Lazy<string> Started = new(Start);

    public static string ConnectionString => Started.Value;

    private static string Start()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "CoffeeCodex.slnx")))
        {
            folder = folder.Parent ?? throw new InvalidOperationException("Run the tests inside the repository.");
        }

        var tool = Path.Combine(folder.FullName, "tools", "local-storage");
        if (!Directory.Exists(Path.Combine(tool, "node_modules")))
        {
            throw new InvalidOperationException("Run 'npm ci' in tools/local-storage first. The tests need its local storage.");
        }

        var port = FindFreePorts();
        var process = Process.Start(new ProcessStartInfo("node", ["start.mjs", $"{port}"])
        {
            WorkingDirectory = tool,
            RedirectStandardInput = true,
        })!;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => process.StandardInput.Close();
        for (var service = 0; service < 3; service++)
        {
            WaitFor(port + service);
        }

        return $"DefaultEndpointsProtocol=http;AccountName={Account};AccountKey={Key}"
            + $";BlobEndpoint=http://127.0.0.1:{port}/{Account}"
            + $";QueueEndpoint=http://127.0.0.1:{port + 1}/{Account}"
            + $";TableEndpoint=http://127.0.0.1:{port + 2}/{Account}";
    }

    private static int FindFreePorts()
    {
        while (true)
        {
            var port = Random.Shared.Next(20_000, 40_000);
            try
            {
                for (var service = 0; service < 3; service++)
                {
                    using var listener = new TcpListener(IPAddress.Loopback, port + service);
                    listener.Start();
                }

                return port;
            }
            catch (SocketException)
            {
                // Something else uses it.
            }
        }
    }

    private static void WaitFor(int port)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                using var client = new TcpClient();
                client.Connect(IPAddress.Loopback, port);
                return;
            }
            catch (SocketException) when (waited.Elapsed < TimeSpan.FromSeconds(30))
            {
                Thread.Sleep(100);
            }
        }
    }
}
