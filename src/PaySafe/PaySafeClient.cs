using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using PaySafe.Resources;

namespace PaySafe;

/// <summary>Sandbox or production, derived from the key prefix.</summary>
public enum PaySafeEnvironment
{
    Test,
    Live,
}

/// <summary>Options for PaySafeClient. Every option has a sensible default.</summary>
public sealed class PaySafeClientOptions
{
    /// <summary>Secret key. Defaults to PAYSAFE_SECRET_KEY.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Defaults to PAYSAFE_BASE_URL, then https://api.paysafe.co.tz.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Per-attempt timeout (default 30 s).</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Retries after the first attempt (default 4, so 5 attempts).</summary>
    public int MaxRetries { get; set; } = 4;

    /// <summary>Value for the PaySafe-Version header.</summary>
    public string? ApiVersion { get; set; }

    /// <summary>Your own HttpClient. Build it with a handler that has AllowAutoRedirect = false; the SDK refuses responses from any other origin.</summary>
    public HttpClient? HttpClient { get; set; }

    /// <summary>Receives one record per attempt; never contains the key or bodies.</summary>
    public Action<LogRecord>? Logger { get; set; }

    public string? UserAgentSuffix { get; set; }

    /// <summary>Allow a plain-http base URL for a non-loopback host.</summary>
    public bool AllowInsecureHttp { get; set; }

    /// <summary>Test hook: replaces Task.Delay between attempts and polls.</summary>
    public Func<TimeSpan, CancellationToken, Task> Sleeper { get; set; } = (d, ct) => Task.Delay(d, ct);

    /// <summary>Test hook: source of jitter.</summary>
    public Func<double> Random { get; set; } = () => System.Random.Shared.NextDouble();
}

/// <summary>Client for one PaySafe project in one environment. Thread-safe; create one per process.</summary>
public sealed class PaySafeClient : IDisposable
{
    public const string Version = "0.1.0";
    public const string DefaultBaseUrl = "https://api.paysafe.co.tz";
    public const long MaxResponseBytes = 16L * 1024 * 1024;
    private static readonly TimeSpan InitialBackoff = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan InProgressSleep = TimeSpan.FromSeconds(1);

    private readonly PaySafeClientOptions _options;
    private readonly string _key;
    private readonly Uri _baseUri;
    private readonly string _userAgent;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public PaySafeClient() : this(new PaySafeClientOptions())
    {
    }

    public PaySafeClient(string apiKey) : this(new PaySafeClientOptions { ApiKey = apiKey })
    {
    }

    public PaySafeClient(PaySafeClientOptions options)
    {
        _options = options;
        var key = options.ApiKey ?? System.Environment.GetEnvironmentVariable("PAYSAFE_SECRET_KEY");
        if (string.IsNullOrEmpty(key))
        {
            throw new ConfigurationException("No API key given and PAYSAFE_SECRET_KEY is not set");
        }

        if (!Validate.IsApiKeyShape(key))
        {
            throw new ConfigurationException("API key contains invalid characters");
        }

        Environment = key.StartsWith("paysafe_test_", StringComparison.Ordinal) ? PaySafeEnvironment.Test
            : key.StartsWith("paysafe_live_", StringComparison.Ordinal) ? PaySafeEnvironment.Live
            : throw new ConfigurationException("API key must start with paysafe_test_ or paysafe_live_");
        _key = key;

        var url = options.BaseUrl;
        if (string.IsNullOrEmpty(url))
        {
            url = System.Environment.GetEnvironmentVariable("PAYSAFE_BASE_URL");
        }

        if (string.IsNullOrEmpty(url))
        {
            url = DefaultBaseUrl;
        }

        if (url.Any(char.IsWhiteSpace) || Validate.HasControl(url, false))
        {
            throw new ConfigurationException("baseUrl contains whitespace or control characters");
        }

        url = url.TrimEnd('/');
        if (url.EndsWith("/v1", StringComparison.Ordinal))
        {
            url = url[..^3];
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) || string.IsNullOrEmpty(parsed.Host)
            || parsed.UserInfo.Length > 0 || parsed.Query.Length > 0 || parsed.Fragment.Length > 0)
        {
            throw new ConfigurationException("baseUrl must be an absolute URL without credentials, query or fragment");
        }

        if (parsed.Scheme != Uri.UriSchemeHttps && !(parsed.Scheme == Uri.UriSchemeHttp && (options.AllowInsecureHttp || Validate.IsLoopback(parsed.Host))))
        {
            throw new ConfigurationException("baseUrl must use https (plain http is only allowed for localhost or with AllowInsecureHttp)");
        }

        _baseUri = new Uri(url);
        if (options.Timeout <= TimeSpan.Zero)
        {
            throw new ConfigurationException("timeout must be positive");
        }

        if (options.MaxRetries < 0)
        {
            throw new ConfigurationException("maxRetries must be zero or more");
        }

        if (options.UserAgentSuffix != null && Validate.HasControl(options.UserAgentSuffix, false))
        {
            throw new ConfigurationException("userAgentSuffix contains control characters");
        }

        _userAgent = $"paysafe-dotnet/{Version} (.NET {System.Environment.Version}; {RuntimeInformation.OSDescription})"
            + (options.UserAgentSuffix != null ? " " + options.UserAgentSuffix : "");
        if (options.HttpClient != null)
        {
            _http = options.HttpClient;
        }
        else
        {
            _http = new HttpClient(new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                ConnectTimeout = TimeSpan.FromSeconds(10),
            })
            {
                Timeout = System.Threading.Timeout.InfiniteTimeSpan,
            };
            _ownsHttp = true;
        }

        Payments = new PaymentsResource(this);
        PaymentLinks = new PaymentLinksResource(this);
        ControlNumbers = new ControlNumbersResource(this);
        Refunds = new RefundsResource(this);
        Topups = new TopupsResource(this);
        Balance = new BalanceResource(this);
        Customers = new CustomersResource(this);
        Transfers = new TransfersResource(this);
        WebhookEndpoints = new WebhookEndpointsResource(this);
        Events = new EventsResource(this);
    }

    public PaySafeEnvironment Environment { get; }

    public PaymentsResource Payments { get; }

    public PaymentLinksResource PaymentLinks { get; }

    public ControlNumbersResource ControlNumbers { get; }

    public RefundsResource Refunds { get; }

    public TopupsResource Topups { get; }

    public BalanceResource Balance { get; }

    public CustomersResource Customers { get; }

    public TransfersResource Transfers { get; }

    public WebhookEndpointsResource WebhookEndpoints { get; }

    public EventsResource Events { get; }

    /// <summary>Low-level escape hatch: any method and path under /v1 with the decoded response.</summary>
    public Task<ApiResponse> RequestAsync(
        string method,
        string path,
        IReadOnlyDictionary<string, string?>? query = null,
        byte[]? body = null,
        RequestOptions? options = null,
        CancellationToken cancellationToken = default) =>
        SendAsync(method.ToUpperInvariant(), "/" + path.TrimStart('/'), query, body, options, cancellationToken);

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    internal Task PauseAsync(TimeSpan duration, CancellationToken cancellationToken) => _options.Sleeper(duration, cancellationToken);

    internal async Task<ApiResponse> SendAsync(
        string method,
        string path,
        IEnumerable<KeyValuePair<string, string?>>? query,
        byte[]? body,
        RequestOptions? options,
        CancellationToken cancellationToken)
    {
        var opts = RequestOptions.OrDefault(options);
        opts.Check();
        var target = new StringBuilder(_baseUri.AbsoluteUri.TrimEnd('/')).Append(path);
        var first = true;
        foreach (var (key, value) in query ?? Enumerable.Empty<KeyValuePair<string, string?>>())
        {
            if (value == null)
            {
                continue;
            }

            Validate.QueryValue(key, value);
            target.Append(first ? '?' : '&').Append(Uri.EscapeDataString(key)).Append('=').Append(Uri.EscapeDataString(value));
            first = false;
        }

        if (body != null)
        {
            Validate.BodySize(body);
        }

        var uri = new Uri(target.ToString());
        var retryable = method is "GET" or "DELETE" or "PATCH" || opts.IdempotencyKey != null;
        var maxAttempts = 1 + (opts.MaxRetries ?? _options.MaxRetries);
        var attempt = 0;
        while (true)
        {
            attempt++;
            var started = Stopwatch.GetTimestamp();
            ApiResponse response;
            try
            {
                response = await SendOnceAsync(method, uri, body, opts, cancellationToken).ConfigureAwait(false);
            }
            catch (ApiConnectionException e)
            {
                Log(method, path, null, attempt, started, null, e.Message);
                if (!retryable || attempt >= maxAttempts || e is ResponseTooLargeException)
                {
                    throw;
                }

                await _options.Sleeper(Backoff(attempt), cancellationToken).ConfigureAwait(false);
                continue;
            }

            Log(method, path, response.Status, attempt, started, response.RequestId, null);
            if (response.Status < 300)
            {
                return response;
            }

            if (response.Status < 400)
            {
                throw new ApiException(new ErrorInfo(
                    response.Status, "unexpected_redirect", "The API answered with a redirect, which this SDK never follows",
                    response.RequestId, null, null, null, response.Headers, null, null));
            }

            var error = ErrorMapper.FromResponse(response);
            var delay = RetryDelay(error, retryable, attempt);
            if (delay == null || attempt >= maxAttempts)
            {
                throw error;
            }

            await _options.Sleeper(delay.Value, cancellationToken).ConfigureAwait(false);
        }
    }

    private TimeSpan? RetryDelay(ApiException error, bool retryable, int attempt)
    {
        if (error.Code == "idempotency_in_progress")
        {
            return InProgressSleep;
        }

        if (error.Status is 429 or 503)
        {
            return error.RetryAfter is { } s ? TimeSpan.FromSeconds(s) : Backoff(attempt);
        }

        if (error.Status >= 500 && error.Code != "provider_error" && retryable)
        {
            return Backoff(attempt);
        }

        return null;
    }

    private TimeSpan Backoff(int attempt)
    {
        var ceiling = Math.Min((long)MaxBackoff.TotalMilliseconds, (long)InitialBackoff.TotalMilliseconds << Math.Min(attempt - 1, 20));
        return TimeSpan.FromMilliseconds(Math.Floor(_options.Random() * (ceiling + 1)));
    }

    private async Task<ApiResponse> SendOnceAsync(string method, Uri uri, byte[]? body, RequestOptions opts, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), uri);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _key);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
        if (_options.ApiVersion != null)
        {
            request.Headers.TryAddWithoutValidation("PaySafe-Version", _options.ApiVersion);
        }

        if (opts.IdempotencyKey != null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", opts.IdempotencyKey);
        }

        if (opts.RequestId != null)
        {
            request.Headers.TryAddWithoutValidation("X-Request-ID", opts.RequestId);
        }

        foreach (var (name, value) in opts.Headers)
        {
            request.Headers.Remove(name);
            request.Headers.TryAddWithoutValidation(name, value);
        }

        if (body != null)
        {
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        var timeout = opts.Timeout ?? _options.Timeout;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            var headers = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var h in response.Headers.Concat(response.Content.Headers))
            {
                headers[h.Key.ToLowerInvariant()] = string.Join(", ", h.Value);
            }

            var final = response.RequestMessage?.RequestUri;
            if (final != null && (final.Scheme != _baseUri.Scheme || !string.Equals(final.Host, _baseUri.Host, StringComparison.OrdinalIgnoreCase) || final.Port != _baseUri.Port))
            {
                throw new ApiException(new ErrorInfo(status, "unexpected_redirect", "The HTTP client followed a redirect to another origin", null, null, null, null, headers, null, null));
            }

            if (response.Content.Headers.ContentLength > MaxResponseBytes)
            {
                throw new ResponseTooLargeException();
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            using var buffered = new MemoryStream();
            var buffer = new byte[65536];
            long total = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, cts.Token).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > MaxResponseBytes)
                {
                    throw new ResponseTooLargeException();
                }

                buffered.Write(buffer, 0, read);
            }

            return new ApiResponse(status, headers, buffered.ToArray(), opts.IdempotencyKey);
        }
        catch (HttpRequestException e)
        {
            throw new ApiConnectionException("Could not reach PaySafe: " + e.Message, e);
        }
        catch (IOException e)
        {
            throw new ApiConnectionException("Connection to PaySafe failed: " + e.Message, e);
        }
        catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiTimeoutException($"Request to PaySafe timed out after {timeout.TotalMilliseconds:F0} ms", e);
        }
    }

    private void Log(string method, string path, int? status, int attempt, long started, string? requestId, string? error)
    {
        _options.Logger?.Invoke(new LogRecord(method, path, status, attempt, Stopwatch.GetElapsedTime(started), requestId, error));
    }
}
