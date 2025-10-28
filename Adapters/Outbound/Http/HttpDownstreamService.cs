using ApiGateway.Ports;
using System.Text;
using System.Text.Json;

namespace ApiGateway.Adapters.Outbound.Http;

/// <summary>
/// HTTP client implementation for calling downstream services
/// This is an outbound adapter that implements the IDownstreamService port
/// </summary>
public class HttpDownstreamService : IDownstreamService
{
    private readonly HttpClient _httpClient;
    private readonly Dictionary<string, string> _serviceUrls;
    private readonly JsonSerializerOptions _jsonOptions;

    public HttpDownstreamService(HttpClient httpClient, Dictionary<string, string> serviceUrls)
    {
        _httpClient = httpClient;
        _serviceUrls = serviceUrls;
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
    }

    public async Task<ServiceResponse> ForwardRequestAsync(
        string serviceName, 
        string path, 
        string method, 
        object? body = null)
    {
        if (!_serviceUrls.TryGetValue(serviceName, out var baseUrl))
        {
            throw new InvalidOperationException($"Service '{serviceName}' not found in configuration");
        }

        var url = $"{baseUrl.TrimEnd('/')}{path}";
        
        try
        {
            HttpResponseMessage response = method.ToUpper() switch
            {
                "GET" => await _httpClient.GetAsync(url),
                "POST" => await SendWithBodyAsync(url, HttpMethod.Post, body),
                "PUT" => await SendWithBodyAsync(url, HttpMethod.Put, body),
                "DELETE" => await _httpClient.DeleteAsync(url),
                _ => throw new NotSupportedException($"HTTP method '{method}' not supported")
            };

            var content = await response.Content.ReadAsStringAsync();
            var headers = response.Headers
                .ToDictionary(h => h.Key, h => string.Join(",", h.Value));

            return new ServiceResponse
            {
                StatusCode = (int)response.StatusCode,
                Content = content,
                Headers = headers
            };
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"Failed to call downstream service: {ex.Message}", ex);
        }
    }

    private async Task<HttpResponseMessage> SendWithBodyAsync(
        string url, 
        HttpMethod method, 
        object? body)
    {
        var request = new HttpRequestMessage(method, url);
        
        if (body != null)
        {
            var json = JsonSerializer.Serialize(body, _jsonOptions);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await _httpClient.SendAsync(request);
    }
}