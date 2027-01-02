using System.Security.Cryptography;
using ClosedXML.Excel;

namespace DeliveryStatus.Tests;

public class CliTests
{
    private static readonly string Sample = FindSample();
    private static string FindSample()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder!.FullName, "samples"))) folder = folder.Parent;
        return Path.Combine(folder.FullName, "samples", "orders.xlsx");
    }
    private static Task<int> Run(TempFolder temp, params string[] args) => Cli.RunAsync(args, temp.Path, _ => null);

    [Fact]
    public async Task Sample_file_gives_a_complete_report_and_stays_unchanged()
    {
        using var temp = new TempFolder();
        var before = SHA256.HashData(File.ReadAllBytes(Sample));
        Assert.Equal(0, await Run(temp, Sample, "report.xlsx"));
        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(Sample)));

        using var source = new XLWorkbook(Sample);
        using var report = new XLWorkbook(temp.File("report.xlsx"));
        Assert.Equal(["Summary", "All orders", "Needs attention"], report.Worksheets.Select(s => s.Name));
        string[] Column(IXLWorksheet sheet, int column) => sheet.Column(column).CellsUsed().Skip(1).Select(c => c.GetString()).ToArray();
        // Same orders, same order as in the shop's file
        Assert.Equal(Column(source.Worksheet(1), 1), Column(report.Worksheet("All orders"), 2));
        Assert.Equal(["#2006", "#2010", "#2013", "#2017", "#2019"], Column(report.Worksheet("Needs attention"), 2));
        Assert.Equal(["Add the tracking code", "Check the tracking code: the carrier does not know it"], Column(report.Worksheet("Needs attention"), 8).TakeLast(2));

        var summary = report.Worksheet("Summary");
        double Value(string name) => summary.Column(1).CellsUsed(c => c.GetString() == name).Single().CellRight().GetDouble();
        Assert.Equal((20, 5, 3, 20), (Value("Orders in the file"), Value("Orders that need attention"), Value("Rows with data problems"), Value("Total")));
        var header = summary.Column(1).CellsUsed(c => c.GetString() == "Status").Single().Address.RowNumber;
        var total = summary.Column(1).CellsUsed(c => c.GetString() == "Total").Single().Address.RowNumber;
        Assert.Equal(20, Enumerable.Range(header + 1, total - header - 1).Sum(row => summary.Cell(row, 2).GetDouble()));
    }

    [Fact]
    public async Task Never_overwrites_a_file()
    {
        using var temp = new TempFolder();
        var path = temp.Workbook(TempFolder.Header, TempFolder.Row("A1", "EZ4000000004"));
        var before = File.ReadAllBytes(path);
        Assert.Equal(1, await Run(temp, "orders.xlsx", "ORDERS.xlsx"));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Text_that_looks_like_a_formula_stays_text()
    {
        using var temp = new TempFolder();
        temp.Workbook(TempFolder.Header, TempFolder.Row("=1+1", "EZ4000000004"));
        Assert.Equal(0, await Run(temp, "orders.xlsx", "report.xlsx"));
        using var report = new XLWorkbook(temp.File("report.xlsx"));
        var cell = report.Worksheet("All orders").Cell("B2");
        Assert.Equal((false, "=1+1"), (cell.HasFormula, cell.GetString()));
        Assert.Equal("Nothing to do", report.Worksheet("Needs attention").Cell("A2").GetString());
    }

    [Fact]
    public async Task Bad_input_ends_with_code_1()
    {
        using var temp = new TempFolder();
        Assert.Equal(1, await Run(temp));
        Assert.Equal(1, await Run(temp, "none.xlsx"));
    }

    [Fact]
    public void Settings_come_from_the_env_file_and_only_accept_test_keys()
    {
        using var temp = new TempFolder();
        Settings Load(string text)
        {
            File.WriteAllText(temp.File(".env"), text);
            return Settings.Load(temp.File(".env"), _ => null);
        }
        Assert.False(Load("").Live);
        Assert.Equal((true, "EZTKabc", 9), (Load("CARRIER_MODE=live\nEASYPOST_API_KEY=EZTKabc\n# MAX_ATTEMPTS=1\nMAX_ATTEMPTS=9").Live,
            Load("CARRIER_MODE=live\nEASYPOST_API_KEY=EZTKabc").ApiKey, Load("MAX_ATTEMPTS=9").MaxAttempts));
        Assert.Contains("required", Assert.Throws<UserError>(() => Load("CARRIER_MODE=live")).Message);
        var refused = Assert.Throws<UserError>(() => Load("CARRIER_MODE=live\nEASYPOST_API_KEY=EZAKproduction")).Message;
        Assert.Contains("test keys", refused);
        Assert.DoesNotContain("production", refused);
        Assert.Throws<UserError>(() => Load("MAX_ATTEMPTS=0"));
    }
}
