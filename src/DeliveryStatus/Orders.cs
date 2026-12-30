using System.Globalization;
using ClosedXML.Excel;

namespace DeliveryStatus;

public record Order(int Row, string OrderId, string Customer, DateTime? OrderDate, string OrderDateText,
    string Carrier, string TrackingCode, IReadOnlyList<string> Problems);

public static class OrderReader
{
    public static readonly string[] Columns = ["Order ID", "Customer", "Order date", "Carrier", "Tracking code"];
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"];

    // Every non-empty row is returned, also the ones with problems, so nothing disappears from the report.
    public static List<Order> Read(string path)
    {
        if (!File.Exists(path)) throw new UserError($"File not found: {path}");
        if (!Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new UserError("The input must be an .xlsx file. Older .xls or .csv files can be saved as .xlsx in Excel.");

        XLWorkbook workbook;
        try
        {
            // Read-only: the shop's file is never written to, and may stay open in Excel.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            workbook = new XLWorkbook(stream);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            throw new UserError($"The Excel file could not be read: {error.Message}");
        }
        using (workbook) return ReadSheet(workbook.Worksheets.First());
    }

    private static List<Order> ReadSheet(IXLWorksheet sheet)
    {
        var used = sheet.RangeUsed() ?? throw new UserError("The first sheet is empty.");
        var headerRow = used.FirstRow().RowNumber();
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in sheet.Row(headerRow).CellsUsed()) index.TryAdd(cell.GetFormattedString().Trim(), cell.Address.ColumnNumber);
        var missing = Columns.Where(name => !index.ContainsKey(name)).ToList();
        if (missing.Count > 0) throw new UserError($"Missing column(s) in row {headerRow}: {string.Join(", ", missing)}");

        var orders = new List<Order>();
        var firstRowOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var row = headerRow + 1; row <= used.LastRow().RowNumber(); row++)
        {
            IXLCell Cell(string name) => sheet.Cell(row, index[name]);
            if (Columns.All(name => Text(Cell(name)) == "")) continue;

            var problems = new List<string>();
            var orderId = Text(Cell("Order ID"));
            if (orderId == "") problems.Add("Missing order ID");
            else if (!firstRowOf.TryAdd(orderId, row)) problems.Add($"Duplicate order ID (first in row {firstRowOf[orderId]})");

            var dateCell = Cell("Order date");
            var date = Date(dateCell);
            if (date is null) problems.Add(Text(dateCell) == "" ? "Missing order date" : "Unreadable order date (use YYYY-MM-DD)");

            var codeCell = Cell("Tracking code");
            var code = Text(codeCell);
            if (code == "") problems.Add("Missing tracking code");
            else if (codeCell.Value.IsNumber && codeCell.Value.GetNumber() >= 1e15)
            {
                // Excel keeps 15 digits only, so a longer code typed as a number is already damaged.
                problems.Add("Tracking code was saved as a number and lost digits (format the column as Text)");
                code = "";
            }
            orders.Add(new Order(row, orderId, Text(Cell("Customer")), date, Text(dateCell), Text(Cell("Carrier")), code, problems));
        }
        return orders.Count > 0 ? orders : throw new UserError("The first sheet has a header row but no orders.");
    }

    private static string Text(IXLCell cell) =>
        (cell.Value.IsNumber ? cell.Value.GetNumber().ToString("0.############", CultureInfo.InvariantCulture)
            : cell.Value.ToString(CultureInfo.InvariantCulture)).Trim();

    private static DateTime? Date(IXLCell cell)
    {
        if (cell.Value.IsDateTime) return cell.Value.GetDateTime();
        // Only one text format is accepted: 03/04/2026 could be March or April.
        return DateTime.TryParseExact(Text(cell), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }
}
