using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Swipeclock;
using Swipeclock.Models;
using System.Threading;
using System.Diagnostics;
using System.Text.Json;

public class SwipeclockHelper
{
    private static readonly HttpClient client = new();

    private static readonly HttpClient getClient = new(
        new HttpClientHandler
        {
            AllowAutoRedirect = false
        });

    private const string API_VERSION = "1";
    private const string PARTNER_ID = "2385";

    private const int MAX_ATTEMPTS = 4;
    private const int INITIAL_RETRY_DELAY_SECONDS = 2;
    private const int MAX_RETRY_DELAY_SECONDS = 60;


// =========================================================
// GLOBAL API CONCURRENCY AND TIMEOUT CONFIGURATION
// =========================================================

    private static SemaphoreSlim apiSemaphore = new(4, 4);

    public static int MaxConcurrentApiRequests { get; private set; } = 4;

    public static TimeSpan ApiRequestTimeout { get; private set; } =
        TimeSpan.FromSeconds(60);

    public static void ConfigureApiRequests(
        int maxConcurrentRequests,
        TimeSpan requestTimeout)
    {
        if (maxConcurrentRequests < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxConcurrentRequests));
        }

        if (requestTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(requestTimeout));
        }

        // Call only during initialization, before any API requests.
        var previousSemaphore = apiSemaphore;

        apiSemaphore = new SemaphoreSlim(
            maxConcurrentRequests,
            maxConcurrentRequests);

        previousSemaphore.Dispose();

        MaxConcurrentApiRequests = maxConcurrentRequests;
        ApiRequestTimeout = requestTimeout;

        client.Timeout = requestTimeout;
        getClient.Timeout = requestTimeout;

        Console.WriteLine(
            $"Maximum concurrent Swipeclock API requests: " +
            $"{MaxConcurrentApiRequests}");

        Console.WriteLine(
            $"Swipeclock API request timeout: " +
            $"{ApiRequestTimeout.TotalSeconds:N0} seconds");
    }


// =========================================================
// SHARED API RATE-LIMIT COOLDOWN
// =========================================================

    private static readonly object apiCooldownLock = new();

    private static DateTimeOffset apiCooldownUntilUtc =
        DateTimeOffset.MinValue;

    private static long totalApiAttempts;
    private static long totalApiRetries;
    private static long totalApiRateLimits;
    private static long totalApiTimeouts;

    public static long TotalApiAttempts =>
        Interlocked.Read(ref totalApiAttempts);

    public static long TotalApiRetries =>
        Interlocked.Read(ref totalApiRetries);

    public static long TotalApiRateLimits =>
        Interlocked.Read(ref totalApiRateLimits);

    public static long TotalApiTimeouts =>
        Interlocked.Read(ref totalApiTimeouts);


    private static void ExtendApiCooldown(TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
        {
            return;
        }

        DateTimeOffset proposedCooldown =
            DateTimeOffset.UtcNow.Add(delay);

        bool cooldownExtended = false;

        lock (apiCooldownLock)
        {
            if (proposedCooldown > apiCooldownUntilUtc)
            {
                apiCooldownUntilUtc = proposedCooldown;
                cooldownExtended = true;
            }
        }

        if (cooldownExtended)
        {
            Console.WriteLine(
                $"Swipeclock global API cooldown extended " +
                $"until {proposedCooldown:O}.");
        }
    }


    private static TimeSpan GetRemainingApiCooldown()
    {
        lock (apiCooldownLock)
        {
            TimeSpan remaining =
                apiCooldownUntilUtc - DateTimeOffset.UtcNow;

            return remaining > TimeSpan.Zero
                ? remaining
                : TimeSpan.Zero;
        }
    }


    private static async Task AcquireApiPermitAsync()
    {
        while (true)
        {
            TimeSpan remaining = GetRemainingApiCooldown();

            if (remaining > TimeSpan.Zero)
            {
                await Task.Delay(
                    remaining > TimeSpan.FromSeconds(30)
                        ? TimeSpan.FromSeconds(30)
                        : remaining);

                continue;
            }

            await apiSemaphore.WaitAsync();

            // Recheck after acquiring the permit because another
            // request may have established a cooldown while we waited.
            if (GetRemainingApiCooldown() == TimeSpan.Zero)
            {
                return;
            }

            apiSemaphore.Release();
        }
    }


    // =========================================================
    // DETERMINE WHETHER HTTP STATUS IS RETRYABLE
    // =========================================================

    private static bool IsRetryableStatusCode(
        HttpStatusCode statusCode)
    {
        return statusCode switch
        {
            HttpStatusCode.RequestTimeout => true,
            HttpStatusCode.TooManyRequests => true,
            HttpStatusCode.InternalServerError => true,
            HttpStatusCode.BadGateway => true,
            HttpStatusCode.ServiceUnavailable => true,
            HttpStatusCode.GatewayTimeout => true,
            _ => false
        };
    }

    // =========================================================
    // CALCULATE RETRY DELAY
    // =========================================================

    private static TimeSpan GetRetryDelay(
        int attempt,
        RetryConditionHeaderValue? retryAfter = null)
    {
        if (retryAfter?.Delta is TimeSpan delta)
        {
            return delta > TimeSpan.Zero
                ? delta
                : TimeSpan.Zero;
        }

        if (retryAfter?.Date is DateTimeOffset retryDate)
        {
            TimeSpan delay = retryDate - DateTimeOffset.UtcNow;

            return delay > TimeSpan.Zero
                ? delay
                : TimeSpan.Zero;
        }

        double seconds = Math.Min(
            MAX_RETRY_DELAY_SECONDS,
            INITIAL_RETRY_DELAY_SECONDS *
            Math.Pow(2, attempt - 1));

        // Add jitter to avoid synchronized retry attempts.
        double jitter = Random.Shared.NextDouble();

        return TimeSpan.FromSeconds(seconds + jitter);
    }

    // =========================================================
    // CENTRALIZED HTTP GET WITH AUTOMATIC RETRIES
    // =========================================================


    private static async Task<string> ExecuteGetWithRetryAsync(
        Uri requestUri,
        string token,
        bool includeIntegrationHeaders = false)
    {
        for (int attempt = 1; attempt <= MAX_ATTEMPTS; attempt++)
        {
            TimeSpan retryDelay;

            await AcquireApiPermitAsync();

            Interlocked.Increment(ref totalApiAttempts);

            var stopwatch = Stopwatch.StartNew();

            try
            {
                using var request = new HttpRequestMessage(
                    HttpMethod.Get,
                    requestUri);

                request.Headers.Authorization =
                    new AuthenticationHeaderValue(
                        "Bearer", token);

                if (includeIntegrationHeaders)
                {
                    request.Headers.Add(
                        "x-api-version", API_VERSION);

                    request.Headers.Add(
                        "x-integration-partner-id", PARTNER_ID);
                }

                using var response =
                    await getClient.SendAsync(request);

                if (response.IsSuccessStatusCode)
                {
                    return await response.Content
                        .ReadAsStringAsync();
                }

                Console.Error.WriteLine(
                    $"Swipeclock API request failed. " +
                    $"URL: {requestUri.AbsolutePath} | " +
                    $"HTTP: {(int)response.StatusCode} | " +
                    $"Attempt: {attempt}/{MAX_ATTEMPTS}");

                retryDelay = GetRetryDelay(
                    attempt,
                    response.Headers.RetryAfter);


                // =============================================
                // HANDLE RATE LIMITING GLOBALLY
                // =============================================

                if (response.StatusCode ==
                    HttpStatusCode.TooManyRequests)
                {
                    Interlocked.Increment(
                        ref totalApiRateLimits);

                    TimeSpan cooldown =
                        retryDelay > TimeSpan.FromSeconds(2)
                            ? retryDelay
                            : TimeSpan.FromSeconds(2);

                    ExtendApiCooldown(cooldown);
                }
                else if (
                    response.StatusCode ==
                    HttpStatusCode.ServiceUnavailable &&
                    response.Headers.RetryAfter != null)
                {
                    ExtendApiCooldown(retryDelay);
                }


                // =============================================
                // PERMANENT ERRORS OR EXHAUSTED RETRIES
                // =============================================

                // TEMP:
                if (!IsRetryableStatusCode(response.StatusCode) ||
                    attempt == MAX_ATTEMPTS)
                {
                    if (response.StatusCode == HttpStatusCode.BadRequest &&
                        requestUri.AbsolutePath.Contains(
                            "/accruals",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        string errorBody =
                            await response.Content.ReadAsStringAsync();

                        try
                        {
                            using JsonDocument errorJson =
                                JsonDocument.Parse(errorBody);

                            foreach (JsonProperty property in
                                     errorJson.RootElement.EnumerateObject())
                            {
                                Console.Error.WriteLine(
                                    $"  Error property: {property.Name}");

                                if (property.Value.ValueKind ==
                                    JsonValueKind.String)
                                {
                                    string value =
                                        property.Value.GetString() ?? "";

                                    // Print only short diagnostic messages.
                                    // Avoid printing potentially sensitive payloads.
                                    if (value.Length <= 200 &&
                                        property.Name.Equals(
                                            "message",
                                            StringComparison.OrdinalIgnoreCase))
                                    {
                                        Console.Error.WriteLine(
                                            $"  Message: {value}");
                                    }
                                }
                            }
                        }
                        catch (JsonException)
                        {
                            Console.Error.WriteLine(
                                "  Error body is not valid JSON.");
                        }

                        Console.Error.WriteLine(
                            "Accrual API HTTP 400 diagnostic:");

                        // Avoid exposing response bodies that might contain
                        // employee information or authentication details.
                        // Log only whether a diagnostic body was supplied.
                        Console.Error.WriteLine(
                            $"  Response body present: " +
                            $"{!string.IsNullOrWhiteSpace(errorBody)}");

                        Console.Error.WriteLine(
                            $"  Response content type: " +
                            $"{response.Content.Headers.ContentType?.MediaType
                               ?? "Unknown"}");
                    }


                    if (!response.IsSuccessStatusCode)
                    {
                        string errorBody = await response.Content.ReadAsStringAsync();
                        var exception = new HttpRequestException(
                            $"Swipeclock API returned HTTP {(int)response.StatusCode}.",
                            null,
                            response.StatusCode);

                        if (response.StatusCode == HttpStatusCode.BadRequest &&
                            errorBody?.Contains(
                                "No accrual categories have been defined",
                                StringComparison.OrdinalIgnoreCase) == true)
                        {
                            exception.Data["SwipeclockErrorCode"] =
                                "ACCRUAL_CATEGORIES_NOT_CONFIGURED";
                        }

                        throw exception;
                    }
                }

                /**
                if (!IsRetryableStatusCode(response.StatusCode) ||
                    attempt == MAX_ATTEMPTS)
                {
                    response.EnsureSuccessStatusCode();
                }
                */
            }
            catch (HttpRequestException ex)
                when (ex.StatusCode == null &&
                      attempt < MAX_ATTEMPTS)
            {
                Console.Error.WriteLine(
                    $"Swipeclock network error: " +
                    $"{requestUri.AbsolutePath} | " +
                    $"{ex.Message}");

                retryDelay = GetRetryDelay(attempt);
            }
            catch (OperationCanceledException ex)
            {
                Interlocked.Increment(ref totalApiTimeouts);

                Console.Error.WriteLine(
                    $"Swipeclock API request timed out. " +
                    $"URL: {requestUri.AbsolutePath} | " +
                    $"Attempt: {attempt}/{MAX_ATTEMPTS} | " +
                    $"Duration: " +
                    $"{stopwatch.Elapsed.TotalSeconds:N2}s");

                if (attempt == MAX_ATTEMPTS)
                {
                    throw new TimeoutException(
                        $"Swipeclock API request exhausted " +
                        $"all {MAX_ATTEMPTS} attempts. " +
                        $"Endpoint: {requestUri.AbsolutePath}",
                        ex);
                }

                retryDelay = GetRetryDelay(attempt);
            }
            finally
            {
                stopwatch.Stop();

                apiSemaphore.Release();

                Console.WriteLine(
                    $"Swipeclock GET: " +
                    $"{requestUri.AbsolutePath} " +
                    $"| Attempt: {attempt}/{MAX_ATTEMPTS} " +
                    $"| Duration: " +
                    $"{stopwatch.Elapsed.TotalSeconds:N3}s");
            }

            Interlocked.Increment(ref totalApiRetries);

            Console.WriteLine(
                $"Retrying {requestUri.AbsolutePath} " +
                $"in {retryDelay.TotalSeconds:F1} seconds " +
                $"(attempt {attempt + 1}/{MAX_ATTEMPTS})...");

            await Task.Delay(retryDelay);
        }

        throw new InvalidOperationException(
            "Unexpected termination of Swipeclock retry loop.");
    }

// =========================================================
// GENERIC HTTP GET
// =========================================================

    public static async Task<string> HttpGetAsync(
        string endpoint,
        Dictionary<string, string> queryParams,
        string token)
    {
        string queryString = string.Join("&",
            queryParams.Select(p =>
                $"{Uri.EscapeDataString(p.Key)}=" +
                $"{Uri.EscapeDataString(p.Value)}"));

        var uriBuilder = new UriBuilder(endpoint);

        if (queryString.Length > 0)
        {
            string existingQuery =
                uriBuilder.Query.TrimStart('?');

            uriBuilder.Query =
                string.IsNullOrEmpty(existingQuery)
                    ? queryString
                    : $"{existingQuery}&{queryString}";
        }

        return await ExecuteGetWithRetryAsync(
            uriBuilder.Uri,
            token,
            includeIntegrationHeaders: true);
    }

// =========================================================
// RETRIEVE SWIPECLOCK API TOKEN
// =========================================================


    public static async Task<string> GetSwipeclockApiToken(
        string siteId)
    {
        await AcquireApiPermitAsync();

        var stopwatch = Stopwatch.StartNew();

        try
        {
            string jwt = JwtSignature.CreateJwt(siteId);

            string token =
                await JwtSignature.GetUserTokenAsync(client, jwt);

            if (string.IsNullOrWhiteSpace(token))
            {
                throw new InvalidOperationException(
                    $"Swipeclock returned an empty token " +
                    $"for site {siteId}.");
            }

            return token;
        }
        finally
        {
            stopwatch.Stop();

            apiSemaphore.Release();

            Console.WriteLine(
                $"Site {siteId}: API token request duration: " +
                $"{stopwatch.Elapsed.TotalSeconds:N3}s");
        }
    }


// =========================================================
// BUILD AND VALIDATE SWIPECLOCK REQUEST URI
// =========================================================

    private static Uri BuildRequestUri(
        string siteId,
        string endpointMethod,
        string? nextPageLink = null)
    {
        string escapedSiteId = Uri.EscapeDataString(siteId);

        string endpointUrl =
            $"https://twpapi.payrollservers.us/api/" +
            $"{escapedSiteId}/{endpointMethod}";

        Uri baseUri = new Uri(endpointUrl);

        Uri requestUri = string.IsNullOrWhiteSpace(nextPageLink)
            ? baseUri
            : new Uri(baseUri, nextPageLink);

        // Do not send bearer tokens to unexpected destinations.

        if (requestUri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(
                requestUri.Host,
                "twpapi.payrollservers.us",
                StringComparison.OrdinalIgnoreCase) ||
            requestUri.Port != 443 ||
            !string.IsNullOrEmpty(requestUri.UserInfo) ||
            !requestUri.AbsolutePath.StartsWith(
                $"/api/{escapedSiteId}/",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Unexpected Swipeclock request URL.");
        }

        return requestUri;
    }

// =========================================================
// RETRIEVE AND DESERIALIZE API RESPONSE
// =========================================================

    public static async Task<T?> GetSwipeclockApiResult<T>(
        string siteId,
        string token,
        string endpointMethod,
        string? nextPageLink = null)
        where T : ApiResponseBase, new()
    {
        Uri requestUri = BuildRequestUri(
            siteId,
            endpointMethod,
            nextPageLink);

        try
        {
            string json = await ExecuteGetWithRetryAsync(
                requestUri,
                token);

            T result = new T();

            result.Deserialize(json);
            result.SetSiteId(siteId);

            return result;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(
                "Swipeclock API operation failed.");

            Console.Error.WriteLine($"Site ID: {siteId}");
            Console.Error.WriteLine(
                $"Endpoint: {endpointMethod}");

            Console.Error.WriteLine($"Error: {ex.Message}");

            throw;
        }
    }

// =========================================================
// RETRIEVE PAGINATED API RESULTS
// =========================================================

    public static async Task<TResponse>
        GetSwipeclockApiPagedResult<TResponse, TItem>(
            string siteId,
            string token,
            string endpointMethod)
        where TResponse : ApiResponsePaged<TItem>, new()
        where TItem : SwipeClockSiteRecordBase
    {
        TResponse combined = new TResponse();

        combined.SetSiteId(siteId);

        string? nextPageLink = null;

        var visitedLinks = new HashSet<string>(
            StringComparer.Ordinal);

        int pageNumber = 0;

        do
        {
            Uri requestUri = BuildRequestUri(
                siteId,
                endpointMethod,
                nextPageLink);

            if (!visitedLinks.Add(requestUri.AbsoluteUri))
            {
                throw new InvalidOperationException(
                    "Swipeclock returned a repeated " +
                    "pagination link.");
            }

            TResponse page =
                await GetSwipeclockApiResult<TResponse>(
                    siteId,
                    token,
                    endpointMethod,
                    nextPageLink)
                ?? throw new InvalidOperationException(
                    "Swipeclock returned no response.");

            pageNumber++;

            Console.WriteLine(
                $"Site {siteId}: {endpointMethod} - " +
                $"page {pageNumber}/{page.TotalPages}, " +
                $"{page.Results.Count:N0} records.");

            if (pageNumber == 1)
            {
                combined.TotalCount = page.TotalCount;
                combined.TotalPages = page.TotalPages;
            }

            combined.Results.AddRange(page.Results);

            nextPageLink = page.NextPageLink;
        } while (!string.IsNullOrWhiteSpace(nextPageLink));

        combined.ResultCount = combined.Results.Count;
        combined.NextPageLink = null;
        combined.PrevPageLink = null;

        if (combined.TotalCount != combined.Results.Count)
        {
            throw new InvalidOperationException(
                $"Expected {combined.TotalCount} records " +
                $"but received {combined.Results.Count}.");
        }

        // Ensure SiteId is populated after combining all pages.
        combined.SetSiteId(siteId);

        return combined;
    }

// =========================================================
// RETRIEVE RAW API JSON
// =========================================================

    public static async Task<string> GetSwipeclockApiResult(
        string siteId,
        string token,
        string endpointMethod)
    {
        Uri requestUri = BuildRequestUri(
            siteId,
            endpointMethod);

        return await ExecuteGetWithRetryAsync(
            requestUri,
            token);
    }
}