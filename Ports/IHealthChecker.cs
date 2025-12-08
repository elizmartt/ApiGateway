using System.Threading.Tasks;

namespace ApiGateway.Ports
{
    /// <summary>
    /// Health check interface for monitoring downstream service health
    /// </summary>
    public interface IHealthChecker
    {
        /// <summary>
        /// Check if a service instance is healthy
        /// </summary>
        Task<bool> CheckHealthAsync(ServiceInstance instance);
        
        /// <summary>
        /// Start periodic health checks for all registered instances
        /// </summary>
        Task StartHealthChecksAsync();
        
        /// <summary>
        /// Stop health checks
        /// </summary>
        Task StopHealthChecksAsync();
    }

    /// <summary>
    /// Health check result
    /// </summary>
    public class HealthCheckResult
    {
        public bool IsHealthy { get; set; }
        public string ServiceId { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public TimeSpan ResponseTime { get; set; }
        public DateTime CheckedAt { get; set; } = DateTime.UtcNow;
    }
}
