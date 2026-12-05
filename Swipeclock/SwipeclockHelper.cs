
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Swipeclock;
using Swipeclock.Models;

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

            try
            {
                // Create a new request for every attempt.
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
                    "Swipeclock API request failed.");

                Console.Error.WriteLine(
                    $"URL: {requestUri.GetLeftPart(UriPartial.Path)}");

                Console.Error.WriteLine(
                    $"HTTP Status: {(int)response.StatusCode}");

                Console.Error.WriteLine(
                    $"Attempt: {attempt}/{MAX_ATTEMPTS}");

                if (!IsRetryableStatusCode(response.StatusCode) ||
                    attempt == MAX_ATTEMPTS)
                {
                    response.EnsureSuccessStatusCode();
                }

                retryDelay = GetRetryDelay(
                    attempt,
                    response.Headers.RetryAfter);
            }
            catch (HttpRequestException ex)
                when (ex.StatusCode == null &&
                      attempt < MAX_ATTEMPTS)
            {
                Console.Error.WriteLine(
                    $"Network error: {ex.Message}");

                retryDelay = GetRetryDelay(attempt);
            }
            catch (TaskCanceledException)
                when (attempt < MAX_ATTEMPTS)
            {
                Console.Error.WriteLine(
                    "Swipeclock API request timed out.");

                retryDelay = GetRetryDelay(attempt);
            }

            Console.WriteLine(
                $"Retrying in {retryDelay.TotalSeconds:F1} seconds " +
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
