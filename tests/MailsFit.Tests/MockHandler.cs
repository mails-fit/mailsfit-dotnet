using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace MailsFit.Tests;

/// <summary>Scripted HttpMessageHandler: each route answers its queued replies in order, repeating the last.</summary>
public sealed class MockHandler : HttpMessageHandler
{
    public sealed record Recorded(HttpMethod Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, string? ContentType, byte[] Body)
    {
        public string BodyText => Encoding.UTF8.GetString(Body);

        public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;
    }

    private sealed record Reply(HttpStatusCode Status, string? Body, string[] Headers, Exception? Error);

    private readonly ConcurrentDictionary<string, Queue<Reply>> _routes = new();

    public List<Recorded> Requests { get; } = [];

    public Recorded Last => Requests[^1];

    /// <summary>Queues a reply; <paramref name="headers"/> are name, value pairs.</summary>
    public MockHandler On(string method, string path, int status, string? body, params string[] headers)
    {
        _routes.GetOrAdd(method + " " + path, _ => new Queue<Reply>()).Enqueue(new Reply((HttpStatusCode)status, body, headers, null));
        return this;
    }

    /// <summary>Queues a connection failure.</summary>
    public MockHandler Fail(string method, string path)
    {
        _routes.GetOrAdd(method + " " + path, _ => new Queue<Reply>()).Enqueue(new Reply(0, null, [], new HttpRequestException("connection refused")));
        return this;
    }

    public MailsFitClient Client(int maxRetries = 2) => new(new HttpClient(this), new MailsFitClientOptions
    {
        ApiKey = "mf_live_test",
        BaseUrl = "http://mock.local",
        AllowInsecureHttp = true,
        PollInterval = TimeSpan.FromMilliseconds(10),
        MaxRetries = maxRetries,
    });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        var body = request.Content == null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        lock (Requests)
        {
            Requests.Add(new Recorded(request.Method, request.RequestUri!, headers, request.Content?.Headers.ContentType?.ToString(), body));
        }
        var key = request.Method.Method + " " + request.RequestUri!.AbsolutePath;
        Reply reply;
        if (!_routes.TryGetValue(key, out var queue) || queue.Count == 0)
        {
            reply = new Reply(HttpStatusCode.InternalServerError, "{\"error\":{\"code\":\"no_route\",\"message\":\"" + key + "\"}}", [], null);
        }
        else
        {
            lock (queue)
            {
                reply = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
            }
        }
        if (reply.Error != null)
        {
            throw reply.Error;
        }
        var res = new HttpResponseMessage(reply.Status) { RequestMessage = request };
        if (reply.Body != null)
        {
            res.Content = new StringContent(reply.Body, Encoding.UTF8, "application/json");
        }
        for (var i = 0; i + 1 < reply.Headers.Length; i += 2)
        {
            res.Headers.TryAddWithoutValidation(reply.Headers[i], reply.Headers[i + 1]);
        }
        return res;
    }
}
