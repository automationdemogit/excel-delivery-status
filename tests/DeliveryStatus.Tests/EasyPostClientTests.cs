using System.Net;
using System.Text;
using System.Text.Json;

namespace DeliveryStatus.Tests;

// The real client against a stand-in server: checks what is sent and how answers are handled, not EasyPost itself.
public class EasyPostClientTests
{
    private const string Key = "EZTKsecret";
    private const string Good = """{"status":"in_transit","status_detail":"arrived_at_facility","updated_at":"2026-12-28T10:00:00Z","est_delivery_date":null}""";

    private class Server(params Func<HttpResponseMessage>[] answers) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Seen { get; } = [];
        public bool Hang { get; init; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Seen.Add((request, await request.Content!.ReadAsStringAsync(cancel)));
            if (Hang) await Task.Delay(Timeout.Infinite, cancel);
            return answers[Math.Min(Seen.Count, answers.Length) - 1]();
        }
    }

    private static Func<HttpResponseMessage> Answer(int status, string body) =>
        () => new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private readonly List<TimeSpan> _waits = [];
    private readonly Log _log = new();

    private Task<TrackingResult> Ask(Server server, string carrier = "USPS", int timeoutMs = 5000) =>
        new EasyPostClient(new HttpClient(server), new Settings(true, Key, TimeSpan.FromMilliseconds(timeoutMs), 3), _log,
            time => { _waits.Add(time); return Task.CompletedTask; }).GetStatusAsync("EZ2000000002", carrier, default);

    [Fact]
    public async Task Sends_the_documented_request_and_reads_the_answer()
    {
        var server = new Server(Answer(200, Good));
        var result = await Ask(server);
        Assert.Equal(new TrackingResult("in_transit", "arrived_at_facility", new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc)), result);
        var (request, body) = server.Seen.Single();
        Assert.Equal((HttpMethod.Post, "https://api.easypost.com/v2/trackers"), (request.Method, request.RequestUri!.ToString()));
        Assert.Equal(Key + ":", Encoding.ASCII.GetString(Convert.FromBase64String(request.Headers.Authorization!.Parameter!)));
        var tracker = JsonDocument.Parse(body).RootElement.GetProperty("tracker");
        Assert.Equal(("EZ2000000002", "USPS"), (tracker.GetProperty("tracking_code").GetString(), tracker.GetProperty("carrier").GetString()));
    }

    [Fact]
    public async Task Leaves_the_carrier_out_when_the_file_has_none()
    {
        var server = new Server(Answer(200, Good));
        await Ask(server, carrier: "");
        Assert.DoesNotContain("carrier", server.Seen.Single().Body);
    }

    [Fact]
    public async Task Tries_again_after_rate_limit_and_outage()
    {
        var limited = () =>
        {
            var response = Answer(429, "{}")();
            response.Headers.Add("Retry-After", "7");
            return response;
        };
        var server = new Server(limited, Answer(503, "<html>"), Answer(200, Good));
        Assert.Equal("in_transit", (await Ask(server)).Status);
        Assert.Equal([7, 2], _waits.Select(w => w.TotalSeconds));
    }

    [Fact]
    public async Task Gives_up_after_the_last_attempt()
    {
        var server = new Server(() => throw new HttpRequestException(HttpRequestError.ConnectionError));
        Assert.Equal("EasyPost unreachable (ConnectionError)", (await Ask(server)).Error);
        Assert.Equal(3, server.Seen.Count);
    }

    [Fact]
    public async Task Stops_waiting_when_there_is_no_answer()
    {
        var server = new Server { Hang = true };
        Assert.Contains("did not answer within", (await Ask(server, timeoutMs: 30)).Error);
        Assert.Equal(3, server.Seen.Count);
    }

    [Theory]
    [InlineData(401, """{"error":{"code":"X","message":"Bad key"}}""", "EasyPost answered 401: Bad key")]
    [InlineData(422, """{"code":"X","message":"Bad code","errors":[]}""", "EasyPost answered 422: Bad code")]
    [InlineData(200, "[]", "EasyPost answered with something that is not a tracker")]
    [InlineData(200, "{}", "EasyPost answered without a status")]
    public async Task Permanent_errors_are_not_repeated(int status, string body, string expected)
    {
        var server = new Server(Answer(status, body));
        Assert.Equal(expected, (await Ask(server)).Error);
        Assert.Single(server.Seen);
    }

    [Fact]
    public async Task The_key_never_reaches_the_log()
    {
        await Ask(new Server(Answer(500, "{}")));
        Assert.NotEmpty(_log.Lines);
        Assert.DoesNotContain(_log.Lines, line => line.Contains(Key));
    }
}
