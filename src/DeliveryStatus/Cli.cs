namespace DeliveryStatus;

public static class Cli
{
    private const string Usage = """
        Usage: dotnet run --project src/DeliveryStatus -- <orders.xlsx> [report.xlsx]
        Without a second name, the report is saved in the "output" folder.
        """;

    public static async Task<int> RunAsync(string[] args, string folder, Func<string, string?> environment)
    {
        if (args.Length is 0 or > 2 || args[0] is "-h" or "--help")
        {
            Console.WriteLine(Usage);
            return args.Length == 1 ? 0 : 1;
        }
        try
        {
            var settings = Settings.Load(Path.Combine(folder, ".env"), environment);
            var input = Path.GetFullPath(args[0], folder);
            var output = args.Length == 2
                ? Path.GetFullPath(args[1], folder)
                : Path.Combine(folder, "output", $"{Path.GetFileNameWithoutExtension(input)}-report-{DateTime.Now:yyyyMMdd-HHmmss}.xlsx");
            if (!Path.GetExtension(output).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)) throw new UserError("The report name must end in .xlsx.");
            // Refusing every existing file also protects the shop's own file, whatever its path looks like.
            if (File.Exists(output)) throw new UserError($"Nothing was written because this file already exists: {output}");

            var logFolder = Path.Combine(folder, "output");
            Directory.CreateDirectory(logFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            var log = new Log(Path.Combine(logFolder, "app.log"));

            var orders = OrderReader.Read(input);
            log.Info($"Read {orders.Count} order(s) from {Path.GetFileName(input)}, mode: {(settings.Live ? "live (EasyPost test key)" : "mock")}");
            foreach (var order in orders.Where(o => o.Problems.Count > 0)) log.Warn($"Row {order.Row}: {string.Join("; ", order.Problems)}");

            // The time limit is per attempt and set in EasyPostClient.
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            ICarrierClient client = settings.Live ? new EasyPostClient(http, settings, log) : new MockCarrierClient();
            var tracked = await Tracker.TrackAsync(orders, client, log);
            ReportWriter.Write(output, tracked, Path.GetFileName(input), !settings.Live, DateTime.Now);
            log.Info($"{tracked.Count} order(s) in the report, {tracked.Count(o => o.Attention is not null)} need attention");
            Console.WriteLine($"Report: {output}");
            return 0;
        }
        catch (Exception error) when (error is UserError or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"ERROR {error.Message}");
            return 1;
        }
    }
}
