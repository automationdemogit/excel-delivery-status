namespace DeliveryStatus.Tests;

public class TrackingTests
{
    private static Order Order(int row, string code, string carrier = "USPS") =>
        new(row, $"A{row}", "Mai Demo", null, "", carrier, code, code == "" ? ["Missing tracking code"] : []);

    [Fact]
    public async Task Looks_up_a_shared_code_once_and_a_missing_code_never()
    {
        var carrier = new FakeCarrier(_ => new TrackingResult("delivered"));
        var tracked = await Tracker.TrackAsync([Order(2, "C1"), Order(3, "c1"), Order(4, ""), Order(5, "C1", "FedEx")], carrier, new Log());
        Assert.Equal(2, carrier.Calls);
        Assert.Equal(["Delivered", "Delivered", "No tracking code", "Delivered"], tracked.Select(t => t.StatusText));
    }

    [Fact]
    public async Task One_failure_or_crash_does_not_stop_the_others()
    {
        var log = new Log();
        var carrier = new FakeCarrier(code => code switch
        {
            "BAD" => TrackingResult.Failed("reason"),
            "CRASH" => throw new InvalidOperationException("boom"),
            _ => new TrackingResult("in_transit"),
        });
        var tracked = await Tracker.TrackAsync([Order(2, "BAD"), Order(3, "CRASH"), Order(4, "OK")], carrier, log);
        Assert.Equal(["Run the tool again or check by hand: reason", "Run the tool again or check by hand: Unexpected InvalidOperationException", null], tracked.Select(t => t.Attention));
        Assert.Contains("BAD: reason", log.Lines);
    }

    [Theory]
    [InlineData("pre_transit", false)]
    [InlineData("in_transit", false)]
    [InlineData("out_for_delivery", false)]
    [InlineData("available_for_pickup", false)]
    [InlineData("delivered", false)]
    [InlineData("return_to_sender", true)]
    [InlineData("failure", true)]
    [InlineData("unknown", true)]
    [InlineData("cancelled", true)]
    [InlineData("error", true)]
    public void Only_problem_statuses_need_attention(string status, bool needed) =>
        Assert.Equal(needed, new TrackedOrder(Order(2, "C"), new TrackingResult(status)).Attention is not null);

    [Theory]
    [InlineData("EZ1000000001", "pre_transit")]
    [InlineData("EZ2000000002", "in_transit")]
    [InlineData("EZ3000000003", "out_for_delivery")]
    [InlineData("EZ4000000004", "delivered")]
    [InlineData("EZ5000000005", "return_to_sender")]
    [InlineData("EZ6000000006", "failure")]
    [InlineData("EZ7000000007", "unknown")]
    public async Task Mock_answers_the_test_codes(string code, string status) =>
        Assert.Equal(status, (await new MockCarrierClient().GetStatusAsync(code, "USPS", default)).Status);
}
