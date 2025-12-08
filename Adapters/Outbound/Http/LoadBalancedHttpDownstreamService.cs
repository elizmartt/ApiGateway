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

        public async Task<ApiResponse> ForwardRequestAsync(ApiRequest request)
        {
            var stopwatch = Stopwatch.StartNew();
            
            // Determine service name from the path
            var serviceName = DetermineServiceName(request.Path);
            
            // Get next available instance using load balancer
            var instance = await _loadBalancer.GetNextInstanceAsync(serviceName);
            
            if (instance == null)
            {
                _logger.LogError("No healthy instances available for service: {ServiceName}", serviceName);
                return new ApiResponse
                {
                    Success = false,
                    Message = $"Service temporarily unavailable: {serviceName}",
                    StatusCode = 503  // Service Unavailable
                };
            }

            try
            {
                _logger.LogInformation("Forwarding request to {ServiceName} instance {InstanceId} at {BaseUrl}",
                    serviceName, instance.Id, instance.BaseUrl);

                // Build the full URL
                var url = $"{instance.BaseUrl}{request.Path}";
                if (!string.IsNullOrEmpty(request.QueryString))
                {
                    url += request.QueryString;
                }

                // Create HTTP request message
                var httpRequest = new HttpRequestMessage
                {
                    Method = GetHttpMethod(request.Method),
                    RequestUri = new Uri(url)
                };

                // Add headers
                foreach (var header in request.Headers)
                {
                    if (!header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase))
                    {
                        httpRequest.Headers.TryAddWithoutValidation(header.Key, header.Value);
                    }
                }

                // Add body if present
                if (!string.IsNullOrEmpty(request.Body))
                {
                    httpRequest.Content = new StringContent(request.Body, Encoding.UTF8, "application/json");
                }

                // Add custom headers for tracing
                httpRequest.Headers.Add("X-Request-Id", request.RequestId);
                httpRequest.Headers.Add("X-Forwarded-For", request.ClientId);
                httpRequest.Headers.Add("X-Gateway-Time", DateTime.UtcNow.ToString("O"));

                // Execute request with retry policy
                var response = await _retryPolicy.ExecuteAsync(async () =>
                    await _httpClient.SendAsync(httpRequest));

                stopwatch.Stop();

                var responseBody = await response.Content.ReadAsStringAsync();

                _logger.LogInformation("Request {RequestId} completed in {ElapsedMs}ms with status {StatusCode}",
                    request.RequestId, stopwatch.ElapsedMilliseconds, response.StatusCode);

                // Decrement connection count for least-connections algorithm
                if (_loadBalancer is LeastConnectionsLoadBalancer lcLoadBalancer)
                {
                    await lcLoadBalancer.ReleaseConnectionAsync(serviceName, instance.Id);
                }

                return new ApiResponse
                {
                    Success = response.IsSuccessStatusCode,
                    Message = responseBody,
                    StatusCode = (int)response.StatusCode,
                    ResponseTime = stopwatch.ElapsedMilliseconds,
                    TargetInstance = instance.Id
                };
            }
            catch (BrokenCircuitException)
            {
                _logger.LogError("Circuit breaker is open for {ServiceName}", serviceName);
                
                // Mark instance as unhealthy
                await _loadBalancer.MarkInstanceUnhealthyAsync(serviceName, instance.Id);
                
                return new ApiResponse
                {
                    Success = false,
                    Message = "Service circuit breaker is open. Too many failures detected.",
                    StatusCode = 503
                };
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "Network error forwarding to {ServiceName} instance {InstanceId}",
                    serviceName, instance.Id);
                
                // Mark instance as unhealthy
                await _loadBalancer.MarkInstanceUnhealthyAsync(serviceName, instance.Id);
                
                // Try another instance if available
                return new ApiResponse
                {
                    Success = false,
                    Message = $"Network error: {ex.Message}",
                    StatusCode = 502  // Bad Gateway
                };
            }
            catch (TaskCanceledException)
            {
                _logger.LogError("Request timeout for {ServiceName} instance {InstanceId}", 
                    serviceName, instance.Id);
                
                return new ApiResponse
                {
                    Success = false,
                    Message = "Request timeout",
                    StatusCode = 504  // Gateway Timeout
                };
            }
            finally
            {
                stopwatch.Stop();
                
                // Always decrement connection count
                if (instance != null && _loadBalancer is LeastConnectionsLoadBalancer lcLoadBalancer)
                {
                    await lcLoadBalancer.ReleaseConnectionAsync(serviceName, instance.Id);
                }
            }
        }

        private string DetermineServiceName(string path)
        {
            // Map paths to service names based on your architecture
            if (path.Contains("/diagnosis", StringComparison.OrdinalIgnoreCase))
                return "DiagnosisService";
            if (path.Contains("/doctor", StringComparison.OrdinalIgnoreCase))
                return "DoctorService";
            if (path.Contains("/image-analysis", StringComparison.OrdinalIgnoreCase))
                return "ImageAnalysisService";
            if (path.Contains("/symptom", StringComparison.OrdinalIgnoreCase))
                return "SymptomAnalysisService";
            if (path.Contains("/lab", StringComparison.OrdinalIgnoreCase))
                return "LabAnalysisService";
            
            // Default fallback
            return "DefaultService";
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

    /// <summary>
    /// Enhanced API Response with load balancing metadata
    /// </summary>
    public class ApiResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int StatusCode { get; set; }
        public string RequestId { get; set; } = Guid.NewGuid().ToString();
        public long ResponseTime { get; set; }
        public string? TargetInstance { get; set; }  // Which instance handled the request
    }

    /// <summary>
    /// API Request model
    /// </summary>
    public class ApiRequest
    {
        public string RequestId { get; set; } = Guid.NewGuid().ToString();
        public string ClientId { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string Method { get; set; } = "GET";
        public string? QueryString { get; set; }
        public string? Body { get; set; }
        public Dictionary<string, string> Headers { get; set; } = new();
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}
