using ApiGateway.Core.Services;
using Microsoft.AspNetCore.Mvc;
using ApiGateway.Ports;

namespace ApiGateway.Adapters.Inbound.Http.Controllers;

///REST API controller
[ApiController]
[Route("gateway")]
///
public class GatewayController : ControllerBase
{
    private readonly GatewayService _gatewayService;

    public GatewayController(GatewayService gatewayService)
    {
        _gatewayService = gatewayService;
    }

    /// <summary>
    /// Main gateway endpoint forwards requests to downstream services
    /// </summary>
    [HttpGet("api/{*path}")]
    [HttpPost("api/{*path}")]
    [HttpPut("api/{*path}")]
    [HttpDelete("api/{*path}")]
    public async Task<IActionResult> ForwardRequest(string path)
    {
        // Extract client ID from header 
        var clientId = Request.Headers["X-Client-Id"].FirstOrDefault() ?? "anonymous";

        object? body = null;
        if (Request.ContentLength > 0)
        {
            using var reader = new StreamReader(Request.Body);
            var bodyText = await reader.ReadToEndAsync();
            body = bodyText;
        }

        // Create domain request object
        var apiRequest = new ApiRequest
        {
            ClientId = clientId,
            Endpoint = $"/api/{path}",
            Path = $"/api/{path}",
            Method = Request.Method,
            Body = body,
            Headers = Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString())
        };

        // Call core domain service
        var response = await _gatewayService.ProcessRequestAsync(apiRequest);

        var rateLimitInfo = await _gatewayService.GetRateLimitInfoAsync(clientId, apiRequest.Endpoint);
        Response.Headers.Append("X-RateLimit-Remaining", rateLimitInfo.RemainingRequests.ToString());

        // Convert domain response to HTTP response
        return StatusCode(response.StatusCode, new
        {
            success = response.Success,
            message = response.Message,
            requestId = apiRequest.RequestId
        });
    }


    /// Health check endpoint
    [HttpGet("health")]
    public async Task<IActionResult> HealthCheck([FromServices] IRateLimiter limiter)
    {
        var clientId = Request.Headers["X-Client-Id"].FirstOrDefault() ?? "anonymous";
        var endpoint = "/health"; // normalize a fixed key
        if (!await limiter.IsRequestAllowedAsync(clientId, endpoint))
            return StatusCode(429, new { message = "Rate limit exceeded" });

        return Ok(new { status = "healthy", timestamp = DateTime.UtcNow });
    }



    /// Get rate limit information for current client

    [HttpGet("ratelimit")]
    public async Task<IActionResult> GetRateLimitInfo([FromQuery] string endpoint = "/api")
    {
        var clientId = Request.Headers["X-Client-Id"].FirstOrDefault() ?? "anonymous";
        var info = await _gatewayService.GetRateLimitInfoAsync(clientId, endpoint);

        return Ok(info);
    }
}