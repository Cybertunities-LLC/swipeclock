using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Swipeclock;
using Swipeclock.Models;

public class SwipeclockHelper
{
    private static readonly HttpClient client = new();

    public static async Task<string> HttpGetAsync(string endpoint, Dictionary<string, string> queryParams, string token)
    {
        const string API_VERSION = "1";
        const string PARTNER_ID = "2385";

        string queryString = string.Join("&",
            queryParams.Select(p =>
                $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));

        string url = $"{endpoint}?{queryString}";

        // Create request
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url);

        client.DefaultRequestHeaders.Add("Authorization", "Bearer " + token);
        client.DefaultRequestHeaders.Add("x-api-version", API_VERSION);
        client.DefaultRequestHeaders.Add("x-integration-partner-id", PARTNER_ID);

        try
        {
            using HttpResponseMessage response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            string result = await response.Content.ReadAsStringAsync();
            return result;

        }
        
        catch (HttpRequestException e)
        {
            Console.WriteLine($"HTTP request failed: {e.Message}");
            Console.WriteLine($"Status: {e.StatusCode}");
            throw;
        }
    }
    
   
    public static async Task<string> GetSwipeclockApiToken(string siteId)
    {
        string jwt = JwtSignature.CreateJwt(siteId);
        string token = await JwtSignature.GetUserTokenAsync(client, jwt);
        return token;
    }
    
    public static async Task<T?> GetSwipeclockApiResult<T>(
        string siteId,
        string token,
        string endpointMethod)
        where T : ApiResponseBase, new()
    {
        string endpointUrl =
            $"https://twpapi.payrollservers.us/api/{siteId}/{endpointMethod}";

        using var request = new HttpRequestMessage(HttpMethod.Get, endpointUrl);

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        try
        {
            using var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync();
            T result = new T();
            result.Deserialize(json);
            result.SetSiteId(siteId);
            return result;
        }
        catch (HttpRequestException e)
        {
            Console.WriteLine($"HTTP request failed: {e.Message}");
            Console.WriteLine($"Status: {e.StatusCode}");
            throw;
        }
    }
    public static async Task<T?> GetSwipeclockApiResult<T>(
        string siteId,
        string token,
        string endpointMethod,
        string? nextPageLink = null)
        where T : ApiResponseBase, new()
    {
        string endpointUrl =
            $"https://twpapi.payrollservers.us/api/{Uri.EscapeDataString(siteId)}/{endpointMethod}";

        Uri baseUri = new Uri(endpointUrl);

        Uri requestUri = string.IsNullOrWhiteSpace(nextPageLink)
            ? baseUri
            : new Uri(baseUri, nextPageLink);

        // Don't send the bearer token to an unexpected host or site.
        if (requestUri.Scheme != Uri.UriSchemeHttps ||
            requestUri.Host != baseUri.Host ||
            !requestUri.AbsolutePath.StartsWith(
                $"/api/{Uri.EscapeDataString(siteId)}/",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Unexpected Swipeclock pagination URL.");
        }

        using var request =
            new HttpRequestMessage(HttpMethod.Get, requestUri);

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        try
        {
            using var response = await client.SendAsync(request);

            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();

            T result = new T();
            result.Deserialize(json);
            result.SetSiteId(siteId);

            return result;
        }
        catch (HttpRequestException e)
        {
            Console.WriteLine($"HTTP request failed: {e.Message}");
            Console.WriteLine($"Status: {e.StatusCode}");
            throw;
        }
    }
    
    
    public static async Task<TResponse> GetSwipeclockApiPagedResult<TResponse, TItem>(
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
            StringComparer.OrdinalIgnoreCase);

        int pageNumber = 0;

        do
        {
            TResponse page =
                await GetSwipeclockApiResult<TResponse>(
                    siteId, token, endpointMethod, nextPageLink)
                ?? throw new InvalidOperationException(
                    "Swipeclock returned no response.");

            pageNumber++;

            if (pageNumber == 1)
            {
                combined.TotalCount = page.TotalCount;
                combined.TotalPages = page.TotalPages;
            }

            combined.Results.AddRange(page.Results);

            nextPageLink = page.NextPageLink;

            if (!string.IsNullOrWhiteSpace(nextPageLink) &&
                !visitedLinks.Add(nextPageLink))
            {
                throw new InvalidOperationException(
                    "Swipeclock returned a repeated pagination link.");
            }

        } while (!string.IsNullOrWhiteSpace(nextPageLink));

        combined.ResultCount = combined.Results.Count;
        combined.NextPageLink = null;

        if (combined.TotalCount != combined.Results.Count)
        {
            throw new InvalidOperationException(
                $"Expected {combined.TotalCount} records " +
                $"but received {combined.Results.Count}.");
        }

        return combined;
    }
    
    // TEMP:
    public static async Task<string> GetSwipeclockApiResult(
        string siteId,
        string token,
        string endpointMethod)
    {
        string endpointUrl =
            $"https://twpapi.payrollservers.us/api/{siteId}/{endpointMethod}";

        using var request = new HttpRequestMessage(HttpMethod.Get, endpointUrl);

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        try
        {
            using var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync();
            return json;
        }
        catch (HttpRequestException e)
        {
            Console.WriteLine($"HTTP request failed: {e.Message}");
            Console.WriteLine($"Status: {e.StatusCode}");
            throw;
        }
    }
}