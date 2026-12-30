using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace DeliveryStatus;

// Status uses the EasyPost words (in_transit, delivered, ...). Error is set when the lookup failed.
public record TrackingResult(string? Status, string Detail = "", DateTime? LastUpdate = null, DateTime? ExpectedDelivery = null, string? Error = null)
{
    public static TrackingResult Failed(string error) => new(null, Error: error);
}

// Implement this to add another source, e.g. GHN. Translate its statuses to the EasyPost words.
// Lookup problems are returned as TrackingResult.Failed, not thrown, so one bad code never stops the rest.
public interface ICarrierClient
{
    Task<TrackingResult> GetStatusAsync(string trackingCode, string carrier, CancellationToken cancel);
}

public class MockCarrierClient : ICarrierClient
{
    // EasyPost's public test codes
    private static readonly Dictionary<string, string> Statuses = new()
    {
        ["EZ1000000001"] = "pre_transit",
        ["EZ2000000002"] = "in_transit",
        ["EZ3000000003"] = "out_for_delivery",
        ["EZ4000000004"] = "delivered",
        ["EZ5000000005"] = "return_to_sender",
        ["EZ6000000006"] = "failure",
        ["EZ7000000007"] = "unknown",
    };

    public Task<TrackingResult> GetStatusAsync(string trackingCode, string carrier, CancellationToken cancel) =>
        Task.FromResult(Statuses.TryGetValue(trackingCode.ToUpperInvariant(), out var status)
            ? new TrackingResult(status, "mock answer")
            : TrackingResult.Failed("Tracking code not found (mock)"));
}

public class EasyPostClient(HttpClient http, Settings settings, Log log, Func<TimeSpan, Task>? wait = null) : ICarrierClient
{
    private const string Url = "https://api.easypost.com/v2/trackers";
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);
    private readonly Func<TimeSpan, Task> _wait = wait ?? (time => Task.Delay(time));
    private readonly AuthenticationHeaderValue _auth =
        new("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(settings.ApiKey + ":")));

    public async Task<TrackingResult> GetStatusAsync(string trackingCode, string carrier, CancellationToken cancel)
    {
        for (var attempt = 1; ; attempt++)
        {
            var (result, retry, retryAfter) = await TryOnceAsync(trackingCode, carrier, cancel);
            if (!retry || attempt >= settings.MaxAttempts) return result;
            var pause = retryAfter ?? TimeSpan.FromSeconds(Math.Pow(2, attempt - 1));
            if (pause > MaxWait) pause = MaxWait;
            log.Warn($"{trackingCode}: {result.Error}. Trying again in {pause.TotalSeconds:0.#} s.");
            await _wait(pause);
        }
    }

    private async Task<(TrackingResult Result, bool Retry, TimeSpan? RetryAfter)> TryOnceAsync(string code, string carrier, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(settings.Timeout);
        try
        {
            // Asking again is safe: EasyPost returns the existing tracker for the same code and carrier.
            var tracker = new Dictionary<string, string> { ["tracking_code"] = code };
            if (carrier != "") tracker["carrier"] = carrier;
            using var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(new { tracker }) };
            request.Headers.Authorization = _auth;
            using var response = await http.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (response.IsSuccessStatusCode) return (Parse(body), false, null);

            var temporary = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
            return (TrackingResult.Failed($"EasyPost answered {(int)response.StatusCode}: {ErrorMessage(body)}"),
                temporary, response.Headers.RetryAfter?.Delta);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return (TrackingResult.Failed($"EasyPost did not answer within {settings.Timeout.TotalSeconds:0.#} s"), true, null);
        }
        catch (HttpRequestException error)
        {
            return (TrackingResult.Failed($"EasyPost unreachable ({error.HttpRequestError})"), true, null);
        }
    }

    private static TrackingResult Parse(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            string? Text(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            DateTime? Date(string name) => DateTimeOffset.TryParse(Text(name), out var date) ? date.UtcDateTime : null;
            return Text("status") is { Length: > 0 } status
                ? new TrackingResult(status, Text("status_detail") ?? "", Date("updated_at"), Date("est_delivery_date"))
                : TrackingResult.Failed("EasyPost answered without a status");
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return TrackingResult.Failed("EasyPost answered with something that is not a tracker");
        }
    }

    private static string ErrorMessage(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            if (root.TryGetProperty("error", out var nested)) root = nested;
            return root.TryGetProperty("message", out var message) ? message.ToString() : "no details";
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return "no details";
        }
    }
}
