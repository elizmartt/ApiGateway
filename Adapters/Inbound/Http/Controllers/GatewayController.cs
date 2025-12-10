using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ApiGateway.Core.Services;
using ApiGateway.Ports;
using Microsoft.AspNetCore.Mvc;

namespace ApiGateway.Adapters.Inbound.Http.Controllers;

[ApiController]
[Route("gateway")]
public class GatewayController : ControllerBase
{
    private readonly IGatewayService _gatewayService;
    private readonly IRateLimiter _rateLimiter;

    public GatewayController(IGatewayService gatewayService, IRateLimiter rateLimiter)
    {
        _gatewayService = gatewayService;
        _rateLimiter = rateLimiter;
    }

    /// <summary>
    /// Simple test endpoint that does NOT call downstream services.
    /// Use this to verify you can see responses from the gateway.
    /// </summary>
    [HttpGet("test")]
    public IActionResult Test()
    {
        return Ok(new
        {
            message = "Gateway test OK",
            time = DateTime.UtcNow
        });
    }

    /// <summary>
    /// Health check endpoint for the gateway.
    /// </summary>
    [HttpGet("health")]
    public async Task<IActionResult> Health()
    {
        var clientId = Request.Headers["X-Client-Id"].FirstOrDefault() ?? "anonymous";
        var endpoint = "/health";

        if (!await _rateLimiter.IsRequestAllowedAsync(clientId, endpoint))
        {
            return StatusCode(429, new { message = "Rate limit exceeded" });
        }

        return Ok(new
        {
            status = "healthy",
            timestamp = DateTime.UtcNow
        });
    }

    /// <summary>
    /// Main gateway endpoint that forwards requests to downstream services.
    /// </summary>
    [HttpGet("api/{*path}")]
    [HttpPost("api/{*path}")]
    [HttpPut("api/{*path}")]
    [HttpDelete("api/{*path}")]
    public async Task<IActionResult> ForwardRequest(string path)
    {
        var clientId = Request.Headers["X-Client-Id"].FirstOrDefault() ?? "anonymous";
        var endpoint = "/api/" + path;

        string? body = null;
        if (Request.ContentLength > 0)
        {
            using var reader = new StreamReader(Request.Body);
            body = await reader.ReadToEndAsync();
        }

        var apiRequest = new ApiRequest
        {
            ClientId = clientId,
            Endpoint = endpoint,          // used for rate limiting
            Path = endpoint,              // used for routing / LB
            Method = Request.Method,
            Body = body,
            Headers = Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString())
        };

        // Call core gateway service
        var response = await _gatewayService.ProcessRequestAsync(apiRequest);

        // Rate-limit info header
        var rateLimitInfo = await _gatewayService.GetRateLimitInfoAsync(clientId, endpoint);
        Response.Headers["X-RateLimit-Remaining"] = rateLimitInfo.RemainingRequests.ToString();

        // Optional routing/perf metadata headers
        if (!string.IsNullOrEmpty(response.TargetInstance))
            Response.Headers["X-Target-Instance"] = response.TargetInstance;
        if (response.ResponseTime.HasValue)
            Response.Headers["X-Downstream-Response-Time-Ms"] = response.ResponseTime.Value.ToString();

        // 🔴 IMPORTANT: return downstream JSON body directly
        return new ContentResult
        {
            StatusCode = response.StatusCode,
            ContentType = "application/json",
            Content = response.Message ?? string.Empty
        };
    }

    /// <summary>
    /// Get rate-limit info for the current client.
    /// </summary>
    [HttpGet("ratelimit")]
    public async Task<IActionResult> GetRateLimitInfo([FromQuery] string endpoint = "/api")
    {
        var clientId = Request.Headers["X-Client-Id"].FirstOrDefault() ?? "anonymous";
        var info = await _gatewayService.GetRateLimitInfoAsync(clientId, endpoint);
        return Ok(info);
    }
}
