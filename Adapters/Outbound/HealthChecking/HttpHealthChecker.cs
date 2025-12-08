using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ApiGateway.Ports;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ApiGateway.Adapters.Outbound.HealthChecking
{
    /// <summary>
    /// HTTP-based health checker for monitoring service instances
    /// </summary>
    public class HttpHealthChecker : IHealthChecker, IHostedService
    {
        private readonly HttpClient _httpClient;
        private readonly ILoadBalancer _loadBalancer;
        private readonly ILogger<HttpHealthChecker> _logger;
        private Timer? _healthCheckTimer;
        private readonly TimeSpan _healthCheckInterval = TimeSpan.FromSeconds(30);
        private readonly TimeSpan _healthCheckTimeout = TimeSpan.FromSeconds(5);

        public HttpHealthChecker(
            HttpClient httpClient,
            ILoadBalancer loadBalancer,
            ILogger<HttpHealthChecker> logger)
        {
            _httpClient = httpClient;
            _loadBalancer = loadBalancer;
            _logger = logger;
            _httpClient.Timeout = _healthCheckTimeout;
        }

        public async Task<bool> CheckHealthAsync(ServiceInstance instance)
        {
            try
            {
                var stopwatch = Stopwatch.StartNew();
                
                // Check the health endpoint (standard is /health or /api/health)
                var healthUrl = $"{instance.BaseUrl}/health";
                var response = await _httpClient.GetAsync(healthUrl);
                
                stopwatch.Stop();

                var isHealthy = response.IsSuccessStatusCode;
                
                if (isHealthy)
                {
                    _logger.LogDebug("Health check passed for {ServiceName} instance {InstanceId} in {ResponseTime}ms",
                        instance.ServiceName, instance.Id, stopwatch.ElapsedMilliseconds);
                }
                else
                {
                    _logger.LogWarning("Health check failed for {ServiceName} instance {InstanceId}: {StatusCode}",
                        instance.ServiceName, instance.Id, response.StatusCode);
                }

                instance.IsHealthy = isHealthy;
                instance.LastHealthCheck = DateTime.UtcNow;

                return isHealthy;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "Health check failed for {ServiceName} instance {InstanceId}: Network error",
                    instance.ServiceName, instance.Id);
                
                instance.IsHealthy = false;
                instance.LastHealthCheck = DateTime.UtcNow;
                
                return false;
            }
            catch (TaskCanceledException)
            {
                _logger.LogWarning("Health check timed out for {ServiceName} instance {InstanceId}",
                    instance.ServiceName, instance.Id);
                
                instance.IsHealthy = false;
                instance.LastHealthCheck = DateTime.UtcNow;
                
                return false;
            }
        }

        public Task StartHealthChecksAsync()
        {
            _logger.LogInformation("Starting periodic health checks every {Interval} seconds", 
                _healthCheckInterval.TotalSeconds);

            _healthCheckTimer = new Timer(
                async _ => await PerformHealthChecksAsync(),
                null,
                TimeSpan.Zero,
                _healthCheckInterval);

            return Task.CompletedTask;
        }

        public Task StopHealthChecksAsync()
        {
            _logger.LogInformation("Stopping health checks");
            _healthCheckTimer?.Dispose();
            return Task.CompletedTask;
        }

        private async Task PerformHealthChecksAsync()
        {
            try
            {
                // Get all registered services
                var services = new[] { "DiagnosisService", "DoctorService", "ImageAnalysisService", 
                                       "SymptomAnalysisService", "LabAnalysisService" };

                foreach (var serviceName in services)
                {
                    var instances = await _loadBalancer.GetAllInstancesAsync(serviceName);
                    
                    var healthCheckTasks = new List<Task>();
                    
                    foreach (var instance in instances)
                    {
                        // Check if health check is due (avoid checking too frequently)
                        if (DateTime.UtcNow - instance.LastHealthCheck > TimeSpan.FromSeconds(20))
                        {
                            healthCheckTasks.Add(CheckHealthAsync(instance));
                        }
                    }

                    await Task.WhenAll(healthCheckTasks);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during periodic health checks");
            }
        }

        // IHostedService implementation for background health checking
        public Task StartAsync(CancellationToken cancellationToken)
        {
            return StartHealthChecksAsync();
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return StopHealthChecksAsync();
        }
    }
}
