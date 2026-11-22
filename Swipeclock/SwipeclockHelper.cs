using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Swipeclock;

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

        // Add headers
        // request.Headers.Authorization =
        //     new AuthenticationHeaderValue("Bearer", token);

        // request.Headers.Authorization = new AuthenticationHeaderValue(JwtBearerDefaults.AuthenticationScheme, token);
        
        client.DefaultRequestHeaders.Add("Authorization", "Bearer " + token);
        client.DefaultRequestHeaders.Add("x-api-version", API_VERSION);
        client.DefaultRequestHeaders.Add("x-integration-partner-id", PARTNER_ID);
        // client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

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
    
    public static async Task<T?> GetSwipeclockApiResult<T>(string siteId, string token, string endpointMethod) where T : ApiResponse
    {
        string endpointUrl = $"https://twpapi.payrollservers.us/api/{siteId}/{endpointMethod}";
        using var request = new HttpRequestMessage(HttpMethod.Get, endpointUrl);
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        try
        {
            using var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            T? result = await response.Content.ReadFromJsonAsync<T>();
            
            if (result is null)
            {
                result?.SiteId = siteId;
            }
            
            return result;
        }
        catch (HttpRequestException e)
        {
            Console.WriteLine($"HTTP request failed: {e.Message}");
            Console.WriteLine($"Status: {e.StatusCode}");
            throw;
        }
    }
    public static async Task<string> GetSwipeclockApiResult(string siteId, string token, string endpointMethod)
    {
        string endpointUrl = $"https://twpapi.payrollservers.us/api/{siteId}/{endpointMethod}";
        using var request = new HttpRequestMessage(HttpMethod.Get, endpointUrl);
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        try
        {
            using var response = await client.SendAsync(request);
            string result = await response.Content.ReadAsStringAsync();
            response.EnsureSuccessStatusCode();
            return result;
        }
        catch (HttpRequestException e)
        {
            Console.WriteLine($"HTTP request failed: {e.Message}");
            Console.WriteLine($"Status: {e.StatusCode}");
            throw;
        }
    }
}