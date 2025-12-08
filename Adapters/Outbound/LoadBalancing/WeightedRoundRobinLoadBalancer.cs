using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ApiGateway.Ports;

namespace ApiGateway.Adapters.Outbound.LoadBalancing
{
    /// <summary>
    /// Weighted Round-Robin load balancer
    /// Perfect for AI services where some instances have more GPU/CPU resources
    /// </summary>
    public class WeightedRoundRobinLoadBalancer : ILoadBalancer
    {
        private readonly ConcurrentDictionary<string, WeightedServicePool> _servicePools = new();
        private readonly IHealthChecker _healthChecker;

        public WeightedRoundRobinLoadBalancer(IHealthChecker healthChecker)
        {
            _healthChecker = healthChecker;
        }

        public async Task<ServiceInstance?> GetNextInstanceAsync(string serviceName)
        {
            if (!_servicePools.TryGetValue(serviceName, out var pool))
            {
                return null;
            }

            var healthyInstances = pool.Instances.Where(i => i.IsHealthy).ToList();
            if (!healthyInstances.Any())
            {
                // Recheck health
                foreach (var instance in pool.Instances)
                {
                    instance.IsHealthy = await _healthChecker.CheckHealthAsync(instance);
                }
                
                healthyInstances = pool.Instances.Where(i => i.IsHealthy).ToList();
                if (!healthyInstances.Any())
                {
                    return null;
                }
            }

            // Build weighted list
            var weightedList = new List<ServiceInstance>();
            foreach (var instance in healthyInstances)
            {
                // Add instance multiple times based on weight
                // E.g., weight=3 means instance appears 3 times in selection pool
                for (int i = 0; i < instance.Weight; i++)
                {
                    weightedList.Add(instance);
                }
            }

            // Select from weighted list
            var index = pool.GetNextIndex() % weightedList.Count;
            var selected = weightedList[index];
            selected.ActiveConnections++;

            return selected;
        }

        public Task RegisterInstanceAsync(string serviceName, ServiceInstance instance)
        {
            _servicePools.AddOrUpdate(serviceName,
                new WeightedServicePool { Instances = new List<ServiceInstance> { instance } },
                (key, existing) =>
                {
                    existing.Instances.Add(instance);
                    return existing;
                });

            return Task.CompletedTask;
        }

        public Task UnregisterInstanceAsync(string serviceName, string instanceId)
        {
            if (_servicePools.TryGetValue(serviceName, out var pool))
            {
                pool.Instances.RemoveAll(i => i.Id == instanceId);
            }

            return Task.CompletedTask;
        }

        public Task MarkInstanceUnhealthyAsync(string serviceName, string instanceId)
        {
            if (_servicePools.TryGetValue(serviceName, out var pool))
            {
                var instance = pool.Instances.FirstOrDefault(i => i.Id == instanceId);
                if (instance != null)
                {
                    instance.IsHealthy = false;
                    instance.LastHealthCheck = DateTime.UtcNow;
                }
            }

            return Task.CompletedTask;
        }

        public Task<IEnumerable<ServiceInstance>> GetAllInstancesAsync(string serviceName)
        {
            if (_servicePools.TryGetValue(serviceName, out var pool))
            {
                return Task.FromResult(pool.Instances.AsEnumerable());
            }

            return Task.FromResult(Enumerable.Empty<ServiceInstance>());
        }

        private class WeightedServicePool
        {
            private int _currentIndex = 0;
            public List<ServiceInstance> Instances { get; set; } = new();

            public int GetNextIndex()
            {
                return Interlocked.Increment(ref _currentIndex);
            }
        }
    }
}
