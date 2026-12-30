using ClosedXML.Excel;
using static DeliveryStatus.Tests.TempFolder;

namespace DeliveryStatus.Tests;

public class OrderReaderTests
{
    private static List<Order> Read(params XLCellValue[][] rows)
    {
        using var temp = new TempFolder();
        return OrderReader.Read(temp.Workbook([Header, .. rows]));
    }

    [Fact]
    public void Keeps_rows_with_problems_and_says_what_is_wrong()
    {
        var orders = Read(Row("A1", "C1"), Row("A2", ""), Row("a1", "C3"), Row("A4", "C4", "25/12/26"), Row("", "C5"), Row("A6", "C6", ""));
        Assert.Equal(6, orders.Count);
        Assert.Empty(orders[0].Problems);
        Assert.Equal(["Missing tracking code"], orders[1].Problems);
        Assert.Equal(["Duplicate order ID (first in row 2)"], orders[2].Problems);
        Assert.Equal(["Unreadable order date (use YYYY-MM-DD)"], orders[3].Problems);
        Assert.Equal(["Missing order ID"], orders[4].Problems);
        Assert.Equal(["Missing order date"], orders[5].Problems);
        Assert.Equal(5, orders[3].Row);
    }

    [Fact]
    public void Accepts_number_ids_text_dates_and_skips_blank_rows()
    {
        var orders = Read(Row(1001, "C1", "2026-12-20"), ["", "", "", "", ""], Row(1002, "C2"));
        Assert.Equal(["1001", "1002"], orders.Select(o => o.OrderId));
        Assert.Equal(new DateTime(2026, 12, 20), orders[0].OrderDate);
        Assert.Equal(4, orders[1].Row);
    }

    [Fact]
    public void A_long_code_stored_as_a_number_is_flagged_not_looked_up()
    {
        var orders = Read(Row("A1", 9400111899223197428490d), Row("A2", 123456789012));
        Assert.Contains("lost digits", orders[0].Problems.Single());
        Assert.Equal("", orders[0].TrackingCode);
        Assert.Equal("123456789012", orders[1].TrackingCode);
    }

    [Fact]
    public void Columns_may_be_in_any_order_with_extra_ones()
    {
        using var temp = new TempFolder();
        var order = OrderReader.Read(temp.Workbook(
            ["Note", "TRACKING CODE", "Order ID ", "Customer", "Carrier", "Order date"],
            ["x", "C1", "A1", "Mai", "USPS", new DateTime(2026, 12, 20)])).Single();
        Assert.Equal(("A1", "C1", "USPS"), (order.OrderId, order.TrackingCode, order.Carrier));
    }

    [Fact]
    public void Unusable_files_give_a_readable_error()
    {
        using var temp = new TempFolder();
        string Error(string path) => Assert.Throws<UserError>(() => OrderReader.Read(path)).Message;
        Assert.Contains("Missing column(s) in row 1: Carrier, Tracking code", Error(temp.Workbook(["Order ID", "Customer", "Order date"], ["1", "2", "3"])));
        Assert.Contains("no orders", Error(temp.Workbook(Header)));
        Assert.Contains("not found", Error(temp.File("none.xlsx")));
        File.WriteAllText(temp.File("fake.xlsx"), "not excel");
        Assert.Contains("could not be read", Error(temp.File("fake.xlsx")));
        File.WriteAllText(temp.File("old.csv"), "a,b");
        Assert.Contains("must be an .xlsx", Error(temp.File("old.csv")));
    }

    [Fact]
    public void Works_while_the_file_is_open_elsewhere()
    {
        using var temp = new TempFolder();
        var path = temp.Workbook(Header, Row("A1", "C1"));
        using var open = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        Assert.Single(OrderReader.Read(path));
    }
}
