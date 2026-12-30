#:package ClosedXML@0.105.1
// Rebuilds samples/orders.xlsx. Run from the project folder: dotnet run scripts/make-sample.cs
using ClosedXML.Excel;

string[] names = ["Mai", "An", "Binh", "Chi", "Dung", "Ha", "Khoa", "Linh", "Alex", "Sam"];
string[] codes = ["EZ1000000001", "EZ2000000002", "EZ3000000003", "EZ4000000004", "EZ5000000005", "EZ6000000006", "EZ7000000007"];
int[] picks = [4, 4, 2, 4, 3, 5, 4, 2, 1, 6, 4, 2, 7, 4, 1, 2];

using var workbook = new XLWorkbook();
var sheet = workbook.AddWorksheet("Orders");
string[] headers = ["Order ID", "Customer", "Order date", "Carrier", "Tracking code"];
for (var i = 0; i < headers.Length; i++) sheet.Cell(1, i + 1).Value = headers[i];
sheet.Row(1).Style.Font.SetBold();
var row = 1;
void Add(string id, XLCellValue date, string code)
{
    sheet.Cell(++row, 1).Value = id;
    sheet.Cell(row, 2).Value = $"{names[row % names.Length]} Demo";
    sheet.Cell(row, 3).Value = date;
    if (date.IsDateTime) sheet.Cell(row, 3).Style.DateFormat.Format = "yyyy-mm-dd";
    sheet.Cell(row, 4).Value = "USPS";
    sheet.Cell(row, 5).Value = code;
}
for (var i = 0; i < picks.Length; i++) Add($"#{2001 + i}", new DateTime(2026, 12, 14).AddDays(i * 2 / 3), codes[picks[i] - 1]);
// Rows with mistakes, as they turn up in real files
Add("#2017", new DateTime(2026, 12, 25), "");
Add("#2004", new DateTime(2026, 12, 16), codes[3]);
Add("#2018", "25/12/26", codes[1]);
Add("#2019", new DateTime(2026, 12, 26), "WRONG-CODE-1");
sheet.Column(1).Width = 12; sheet.Column(2).Width = 18; sheet.Column(3).Width = 14; sheet.Column(4).Width = 10; sheet.Column(5).Width = 20;
workbook.SaveAs("samples/orders.xlsx");
Console.WriteLine($"{row - 1} orders written");
