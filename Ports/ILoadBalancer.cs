using System.Collections.Generic;
using System.Threading.Tasks;

namespace ApiGateway.Ports
{
    /// <summary>
    /// Load balancer interface for distributing requests across multiple service instances
    /// </summary>
    public interface ILoadBalancer
    {
        /// <summary>
        /// Get the next available service instance based on the load balancing algorithm
        /// </summary>
        Task<ServiceInstance?> GetNextInstanceAsync(string serviceName);
        
        /// <summary>
        /// Register a new service instance
        /// </summary>
        Task RegisterInstanceAsync(string serviceName, ServiceInstance instance);
        
        /// <summary>
        /// Unregister a service instance
        /// </summary>
        Task UnregisterInstanceAsync(string serviceName, string instanceId);
        
        /// <summary>
        /// Mark an instance as unhealthy
        /// </summary>
        Task MarkInstanceUnhealthyAsync(string serviceName, string instanceId);
        
        /// <summary>
        /// Get all instances for a service
        /// </summary>
        Task<IEnumerable<ServiceInstance>> GetAllInstancesAsync(string serviceName);
    }

    /// <summary>
    /// Represents a service instance
    /// </summary>
    public class ServiceInstance
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string BaseUrl { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public bool IsHealthy { get; set; } = true;
        public int Weight { get; set; } = 1; // For weighted round-robin
        public DateTime LastHealthCheck { get; set; } = DateTime.UtcNow;
        public int ActiveConnections { get; set; } = 0; // For least connections
        public Dictionary<string, string> Metadata { get; set; } = new();
    }
}
