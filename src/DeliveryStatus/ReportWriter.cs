using ClosedXML.Excel;

namespace DeliveryStatus;

public static class ReportWriter
{
    private const string DateFormat = "yyyy-mm-dd";

    public static void Write(string path, IReadOnlyList<TrackedOrder> orders, string sourceName, bool mock, DateTime madeAt)
    {
        using var workbook = new XLWorkbook();
        workbook.Style.Font.FontName = "Calibri";
        WriteSummary(workbook.AddWorksheet("Summary"), orders, sourceName, mock, madeAt);
        WriteTable(workbook.AddWorksheet("All orders"), orders,
            ["Row in file", "Order ID", "Customer", "Order date", "Carrier", "Tracking code", "Status", "Detail", "Expected delivery", "Last update (UTC)", "Data problems"],
            [12, 14, 22, 13, 11, 20, 20, 24, 18, 19, 52],
            o => [o.Order.Row, o.Order.OrderId, o.Order.Customer, OrderDate(o.Order), o.Order.Carrier, o.Order.TrackingCode, o.StatusText,
                o.Result?.Error ?? o.Result?.Detail.Replace('_', ' ') ?? "", Date(o.Result?.ExpectedDelivery), Date(o.Result?.LastUpdate), string.Join("; ", o.Order.Problems)],
            statusColumn: 7);
        WriteTable(workbook.AddWorksheet("Needs attention"), orders.Where(o => o.Attention is not null).ToList(),
            ["Row in file", "Order ID", "Customer", "Order date", "Carrier", "Tracking code", "Status", "What to do"],
            [12, 14, 22, 13, 11, 20, 20, 62],
            o => [o.Order.Row, o.Order.OrderId, o.Order.Customer, OrderDate(o.Order), o.Order.Carrier, o.Order.TrackingCode, o.StatusText, o.Attention!],
            statusColumn: 7);
        workbook.SaveAs(path);
    }

    private static XLCellValue Date(DateTime? date) => date is { } value ? value : Blank.Value;
    private static XLCellValue OrderDate(Order order) => order.OrderDate is { } date ? date : order.OrderDateText;

    private static void WriteSummary(IXLWorksheet sheet, IReadOnlyList<TrackedOrder> orders, string sourceName, bool mock, DateTime madeAt)
    {
        sheet.Column(1).Width = 34;
        sheet.Column(2).Width = 24;
        sheet.Cell("A1").Value = "Delivery status report";
        sheet.Cell("A1").Style.Font.SetBold().Font.SetFontSize(16);
        var row = 2;
        void Line(string name, XLCellValue value, bool bold = false)
        {
            sheet.Cell(++row, 1).Value = name;
            sheet.Cell(row, 2).Value = value;
            sheet.Cell(row, 2).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
            sheet.Range(row, 1, row, 2).Style.Font.SetBold(bold);
        }
        Line("Source file", sourceName);
        Line("Made at", madeAt);
        sheet.Cell(row, 2).Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
        Line("Status source", mock ? "Mock data, not a real carrier" : "EasyPost test mode");
        row++;
        Line("Orders in the file", orders.Count, bold: true);
        Line("Orders that need attention", orders.Count(o => o.Attention is not null), bold: true);
        Line("Rows with data problems", orders.Count(o => o.Order.Problems.Count > 0), bold: true);
        row++;
        Line("Status", "Orders");
        Header(sheet.Range(row, 1, row, 2));
        foreach (var group in orders.GroupBy(o => o.StatusText).OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
        {
            Line(group.Key, group.Count());
            if (group.Any(o => o.Attention is not null)) Highlight(sheet.Range(row, 1, row, 2));
        }
        Line("Total", orders.Count, bold: true);
    }

    private static void WriteTable(IXLWorksheet sheet, IReadOnlyList<TrackedOrder> orders, string[] headers, double[] widths,
        Func<TrackedOrder, XLCellValue[]> cells, int statusColumn)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = headers[i];
            sheet.Column(i + 1).Width = widths[i];
        }
        Header(sheet.Range(1, 1, 1, headers.Length));
        for (var r = 0; r < orders.Count; r++)
        {
            var values = cells(orders[r]);
            for (var c = 0; c < values.Length; c++)
            {
                var cell = sheet.Cell(r + 2, c + 1);
                cell.Value = values[c];
                if (values[c].IsDateTime) cell.Style.DateFormat.Format = DateFormat;
                cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
            }
            if (orders[r].Attention is not null) Highlight(sheet.Range(r + 2, statusColumn, r + 2, statusColumn));
        }
        if (orders.Count == 0) sheet.Cell(2, 1).Value = "Nothing to do";
        else sheet.Range(1, 1, orders.Count + 1, headers.Length).SetAutoFilter();
        sheet.SheetView.FreezeRows(1);
    }

    private static void Header(IXLRange range) =>
        range.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#1F4E78"));

    private static void Highlight(IXLRange range) =>
        range.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FCE4D6")).Font.SetFontColor(XLColor.FromHtml("#9C2A00"));
}
