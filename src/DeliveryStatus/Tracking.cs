using System.Collections.Concurrent;

namespace DeliveryStatus;

public record TrackedOrder(Order Order, TrackingResult? Result)
{
    public string StatusText => Result switch
    {
        null => "No tracking code",
        { Status: null } => "Lookup failed",
        { Status: var status } => Capitalize(status.Replace('_', ' ')),
    };

    // What the shop owner should do about this order, or null when there is nothing to do.
    public string? Attention => Result switch
    {
        null => Order.Problems.FirstOrDefault(p => p.StartsWith("Tracking code")) ?? "Add the tracking code",
        { Status: null, Error: var error } when error?.Contains("not found") == true => "Check the tracking code: the carrier does not know it",
        { Status: null, Error: var error } => $"Run the tool again or check by hand: {error}",
        { Status: "failure" } => "Delivery failed: contact the carrier or the customer",
        { Status: "return_to_sender" } => "Parcel is coming back: contact the customer",
        { Status: "cancelled" } => "Shipment was cancelled: ask the carrier why",
        { Status: "error" } => "The carrier reported an error: contact the carrier",
        { Status: "unknown" } => "Carrier has no information: check the tracking code",
        _ => null,
    };

    private static string Capitalize(string text) => text == "" ? text : char.ToUpperInvariant(text[0]) + text[1..];
}

public static class Tracker
{
    public static async Task<List<TrackedOrder>> TrackAsync(IReadOnlyList<Order> orders, ICarrierClient client, Log log, CancellationToken cancel = default)
    {
        // Orders that share a parcel are looked up once.
        static (string, string) Key(Order order) => (order.TrackingCode.ToUpperInvariant(), order.Carrier.ToUpperInvariant());
        var parcels = orders.Where(order => order.TrackingCode != "").DistinctBy(Key).ToList();
        log.Info($"Looking up {parcels.Count} tracking code(s) for {orders.Count} order(s)");

        var results = new ConcurrentDictionary<(string, string), TrackingResult>();
        await Parallel.ForEachAsync(parcels, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancel }, async (order, token) =>
        {
            TrackingResult result;
            try
            {
                result = await client.GetStatusAsync(order.TrackingCode, order.Carrier, token);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                result = TrackingResult.Failed($"Unexpected {error.GetType().Name}");
            }
            if (result.Error is not null) log.Warn($"{order.TrackingCode}: {result.Error}");
            results[Key(order)] = result;
        });
        return orders.Select(order => new TrackedOrder(order, order.TrackingCode == "" ? null : results[Key(order)])).ToList();
    }
}
