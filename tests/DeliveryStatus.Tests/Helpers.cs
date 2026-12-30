using ClosedXML.Excel;

namespace DeliveryStatus.Tests;

public sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("delivery-").FullName;
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose() => Directory.Delete(Path, recursive: true);

    public string Workbook(params XLCellValue[][] rows)
    {
        var path = File("orders.xlsx");
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Orders");
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++) sheet.Cell(r + 1, c + 1).Value = rows[r][c];
        workbook.SaveAs(path);
        return path;
    }

    public static readonly XLCellValue[] Header = ["Order ID", "Customer", "Order date", "Carrier", "Tracking code"];
    public static XLCellValue[] Row(XLCellValue id, XLCellValue code, XLCellValue? date = null) =>
        [id, "Mai Demo", date ?? new DateTime(2026, 12, 20), "USPS", code];
}

public class FakeCarrier(Func<string, TrackingResult> answer) : ICarrierClient
{
    private int _calls;
    public int Calls => _calls;
    public Task<TrackingResult> GetStatusAsync(string code, string carrier, CancellationToken cancel)
    {
        Interlocked.Increment(ref _calls);
        return Task.FromResult(answer(code));
    }
}
