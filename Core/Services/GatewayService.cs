using ApiGateway.Ports;

namespace ApiGateway.Core.Services;

// Domain Entities in the same file for simplicity
public class ApiRequest
{
    public string RequestId { get; set; } = Guid.NewGuid().ToString();
    public string ClientId { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public string Method { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public object? Body { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public Dictionary<string, string> Headers { get; set; } = new();
}

public class RouteConfig
{
    public string Path { get; set; } = string.Empty;
    public string DownstreamService { get; set; } = string.Empty;
    public string DownstreamPath { get; set; } = string.Empty;
    public List<string> AllowedMethods { get; set; } = new();
}

public class RequestProcessedEvent
{
    public string RequestId { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
    public bool RateLimited { get; set; }
}

/// <summary>
/// Core service that orchestrates API Gateway functionality
/// This is the heart of the hexagonal architecture - pure business logic
/// </summary>
public class GatewayService
{
    private readonly IRateLimiter _rateLimiter;
    private readonly IMessagePublisher _messagePublisher;
    private readonly IDownstreamService _downstreamService;
    private readonly Dictionary<string, RouteConfig> _routes;

    public GatewayService(
        IRateLimiter rateLimiter,
        IMessagePublisher messagePublisher,
        IDownstreamService downstreamService)
    {
        _rateLimiter = rateLimiter;
        _messagePublisher = messagePublisher;
        _downstreamService = downstreamService;
        _routes = InitializeRoutes();
    }

    /// <summary>
    /// Processes an incoming API request through the gateway
    /// </summary>
    public async Task<GatewayResponse> ProcessRequestAsync(ApiRequest request)
    {
        // Step 1: Validate the request
        if (string.IsNullOrEmpty(request.ClientId))
        {
            return new GatewayResponse
            {
                StatusCode = 401,
                Message = "Client ID is required",
                Success = false
            };
        }

        // Step 2: Check rate limiting
        var isAllowed = await _rateLimiter.IsRequestAllowedAsync(request.ClientId, request.Endpoint);
        
        if (!isAllowed)
        {
            // Publish rate limit event to Kafka
            await PublishRequestEventAsync(request, 429, true);
            
            return new GatewayResponse
            {
                StatusCode = 429,
                Message = "Rate limit exceeded",
                Success = false
            };
        }

        // Step 3: Find route configuration
        var route = FindRoute(request.Path);
        if (route == null)
        {
            await PublishRequestEventAsync(request, 404, false);
            
            return new GatewayResponse
            {
                StatusCode = 404,
                Message = "Route not found",
                Success = false
            };
        }

        // Step 4: Validate HTTP method
        if (!route.AllowedMethods.Contains(request.Method.ToUpper()))
        {
            await PublishRequestEventAsync(request, 405, false);
            
            return new GatewayResponse
            {
                StatusCode = 405,
                Message = "Method not allowed",
                Success = false
            };
        }

        // Step 5: Forward request to downstream service
        try
        {
            var serviceResponse = await _downstreamService.ForwardRequestAsync(
                route.DownstreamService,
                route.DownstreamPath,
                request.Method,
                request.Body
            );

            // Step 6: Publish success event to Kafka
            await PublishRequestEventAsync(request, serviceResponse.StatusCode, false);

            return new GatewayResponse
            {
                StatusCode = serviceResponse.StatusCode,
                Message = serviceResponse.Content,
                Success = true,
                Headers = serviceResponse.Headers
            };
        }
        catch (Exception ex)
        {
            // Step 7: Handle errors and publish failure event
            await PublishRequestEventAsync(request, 500, false);

            return new GatewayResponse
            {
                StatusCode = 500,
                Message = $"Error forwarding request: {ex.Message}",
                Success = false
            };
        }
    }

    /// <summary>
    /// Gets rate limit information for a client
    /// </summary>
    public async Task<RateLimitInfo> GetRateLimitInfoAsync(string clientId, string endpoint)
    {
        var remaining = await _rateLimiter.GetRemainingRequestsAsync(clientId, endpoint);
        
        return new RateLimitInfo
        {
            ClientId = clientId,
            Endpoint = endpoint,
            RemainingRequests = remaining
        };
    }

    private RouteConfig? FindRoute(string path)
    {
        // Simple routing logic - can be enhanced
        foreach (var route in _routes.Values)
        {
            if (path.StartsWith(route.Path, StringComparison.OrdinalIgnoreCase))
            {
                return route;
            }
        }
        return null;
    }

    private async Task PublishRequestEventAsync(ApiRequest request, int statusCode, bool rateLimited)
    {
        var evt = new RequestProcessedEvent
        {
            RequestId = request.RequestId,
            ClientId = request.ClientId,
            Endpoint = request.Endpoint,
            StatusCode = statusCode,
            ProcessedAt = DateTime.UtcNow,
            RateLimited = rateLimited
        };

        await _messagePublisher.PublishEventAsync("gateway-events", evt);
    }

    private Dictionary<string, RouteConfig> InitializeRoutes()
    {
        // Example routes - in production, load from configuration
        return new Dictionary<string, RouteConfig>
        {
            ["weather"] = new RouteConfig
            {
                Path = "/api/weather",
                DownstreamService = "WeatherService",
                DownstreamPath = "/weather",
                AllowedMethods = new List<string> { "GET" }
            },
            ["users"] = new RouteConfig
            {
                Path = "/api/users",
                DownstreamService = "UserService",
                DownstreamPath = "/users",
                AllowedMethods = new List<string> { "GET", "POST", "PUT", "DELETE" }
            }
        };
    }
}

public class GatewayResponse
{
    public int StatusCode { get; set; }
    public string Message { get; set; } = string.Empty;
    public bool Success { get; set; }
    public Dictionary<string, string> Headers { get; set; } = new();
}

public class RateLimitInfo
{
    public string ClientId { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public int RemainingRequests { get; set; }
}