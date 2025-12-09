using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using ApiGateway.Ports;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Polly;
using Polly.CircuitBreaker;

namespace ApiGateway.Adapters.Outbound.Http
{
    /// <summary>
    /// Enhanced HTTP client for forwarding requests to downstream services with load balancing
    /// </summary>
    public class LoadBalancedHttpDownstreamService : IDownstreamService
    {
        private readonly HttpClient _httpClient;
        private readonly ILoadBalancer _loadBalancer;
        private readonly ILogger<LoadBalancedHttpDownstreamService> _logger;
        private readonly IAsyncPolicy<HttpResponseMessage> _retryPolicy;

        public LoadBalancedHttpDownstreamService(
            HttpClient httpClient,
            ILoadBalancer loadBalancer,
            ILogger<LoadBalancedHttpDownstreamService> logger)
        {
            _httpClient = httpClient;
            _loadBalancer = loadBalancer;
            _logger = logger;

            // Configure retry policy with circuit breaker
            _retryPolicy = Policy
                .HandleResult<HttpResponseMessage>(r => !r.IsSuccessStatusCode)
                .Or<HttpRequestException>()
                .WaitAndRetryAsync(
                    3,
                    retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
                    onRetry: (outcome, timespan, retryCount, context) =>
                    {
                        var reason = outcome.Result?.StatusCode.ToString() ?? outcome.Exception?.Message;
                        _logger.LogWarning("Retry {RetryCount} after {Delay}s due to: {Reason}",
                            retryCount, timespan.TotalSeconds, reason);
                    })
                .WrapAsync(
                    Policy
                        .HandleResult<HttpResponseMessage>(r => !r.IsSuccessStatusCode)
                        .CircuitBreakerAsync(
                            5,  // Number of consecutive failures before opening circuit
                            TimeSpan.FromSeconds(30),  // Duration circuit stays open
                            onBreak: (result, duration) =>
                            {
                                _logger.LogError("Circuit breaker opened for {Duration}s", duration.TotalSeconds);
                            },
                            onReset: () =>
                            {
                                _logger.LogInformation("Circuit breaker reset");
                            }));
        }

        public async Task<ServiceResponse> ForwardRequestAsync(
            string serviceName,
            string path,
            string method,
            object? body = null)
        {
            var stopwatch = Stopwatch.StartNew();

            // Get next available instance using load balancer
            var instance = await _loadBalancer.GetNextInstanceAsync(serviceName);

            if (instance == null)
            {
                _logger.LogError("No healthy instances available for service: {ServiceName}", serviceName);
                return new ServiceResponse
                {
                    Content = $"Service temporarily unavailable: {serviceName}",
                    StatusCode = 503  // Service Unavailable
                };
            }

            try
            {
                _logger.LogInformation("Forwarding request to {ServiceName} instance {InstanceId} at {BaseUrl}",
                    serviceName, instance.Id, instance.BaseUrl);

                // Build the full URL
                var url = $"{instance.BaseUrl.TrimEnd('/')}{path}";

                // Create HTTP request message
                var httpRequest = new HttpRequestMessage
                {
                    Method = GetHttpMethod(method),
                    RequestUri = new Uri(url)
                };

                // Add body if present
                if (body != null)
                {
                    var json = System.Text.Json.JsonSerializer.Serialize(body);
                    httpRequest.Content = new StringContent(json, Encoding.UTF8, "application/json");
                }

                // Execute request with retry policy
                var response = await _retryPolicy.ExecuteAsync(async () =>
                    await _httpClient.SendAsync(httpRequest));

                stopwatch.Stop();

                var responseBody = await response.Content.ReadAsStringAsync();

                _logger.LogInformation("Request completed in {ElapsedMs}ms with status {StatusCode}",
                    stopwatch.ElapsedMilliseconds, response.StatusCode);

                var headers = response.Headers
                    .ToDictionary(h => h.Key, h => string.Join(",", h.Value));

                return new ServiceResponse
                {
                    Content = responseBody,
                    StatusCode = (int)response.StatusCode,
                    Headers = headers
                };
            }
            catch (BrokenCircuitException)
            {
                _logger.LogError("Circuit breaker is open for {ServiceName}", serviceName);

                // Mark instance as unhealthy
                await _loadBalancer.MarkInstanceUnhealthyAsync(serviceName, instance.Id);

                return new ServiceResponse
                {
                    Content = "Service circuit breaker is open. Too many failures detected.",
                    StatusCode = 503
                };
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "Network error forwarding to {ServiceName} instance {InstanceId}",
                    serviceName, instance.Id);

                // Mark instance as unhealthy
                await _loadBalancer.MarkInstanceUnhealthyAsync(serviceName, instance.Id);

                return new ServiceResponse
                {
                    Content = $"Network error: {ex.Message}",
                    StatusCode = 502  // Bad Gateway
                };
            }
            catch (TaskCanceledException)
            {
                _logger.LogError("Request timeout for {ServiceName} instance {InstanceId}",
                    serviceName, instance.Id);

                return new ServiceResponse
                {
                    Content = "Request timeout",
                    StatusCode = 504  // Gateway Timeout
                };
            }
            finally
            {
                stopwatch.Stop();
            }
        }

        private HttpMethod GetHttpMethod(string method)
        {
            return method?.ToUpperInvariant() switch
            {
                "GET" => HttpMethod.Get,
                "POST" => HttpMethod.Post,
                "PUT" => HttpMethod.Put,
                "DELETE" => HttpMethod.Delete,
                "PATCH" => HttpMethod.Patch,
                "HEAD" => HttpMethod.Head,
                "OPTIONS" => HttpMethod.Options,
                _ => HttpMethod.Get
            };
        }
    }
}
