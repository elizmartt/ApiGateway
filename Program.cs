using ApiGateway.Adapters.Inbound.Http.Controllers;
using ApiGateway.Adapters.Outbound.Http;
using ApiGateway.Adapters.Outbound.HealthChecking;
using ApiGateway.Adapters.Outbound.LoadBalancing;
using ApiGateway.Adapters.Outbound.Messaging;
using ApiGateway.Adapters.Outbound.RateLimiting;
using ApiGateway.Core.Services;
using ApiGateway.Ports;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Configure HttpClient
builder.Services.AddHttpClient();

// -------------------------------
// RATE LIMITING
// -------------------------------
builder.Services.AddSingleton<IRateLimiter>(provider =>
    new InMemoryRateLimiter(requestsPerMinute: 100));

// -------------------------------
// KAFKA MESSAGE PUBLISHER
// -------------------------------
builder.Services.AddSingleton<IMessagePublisher>(provider =>
{
    var kafkaBootstrapServers = builder.Configuration["Kafka:BootstrapServers"]
        ?? "localhost:9092";
    return new KafkaMessagePublisher(kafkaBootstrapServers);
});

// -------------------------------
// NEW: LOAD BALANCING CONFIG
// -------------------------------

// Add HTTP clients for load-balanced downstream service
builder.Services.AddHttpClient<LoadBalancedHttpDownstreamService>();
builder.Services.AddHttpClient<HttpHealthChecker>();

// Register health checker
builder.Services.AddSingleton<IHealthChecker, HttpHealthChecker>();
builder.Services.AddHostedService<HttpHealthChecker>();

// Register load balancer strategy
builder.Services.AddSingleton<ILoadBalancer, WeightedRoundRobinLoadBalancer>();

// Register load-balanced downstream service
builder.Services.AddScoped<IDownstreamService, LoadBalancedHttpDownstreamService>();

// -------------------------------
// CORE DOMAIN SERVICE
// -------------------------------
builder.Services.AddScoped<GatewayService>();

var app = builder.Build();

// Register service instances with load balancer
var serviceUrls = new Dictionary<string, List<string>>
{
    ["WeatherService"] = new()
    {
        "http://localhost:5001",
        "http://localhost:5003"
    },
    ["UserService"] = new()
    {
        "http://localhost:5002",
        "http://localhost:5004"
    }
};

// Initialize service instances
var loadBalancer = app.Services.GetRequiredService<ILoadBalancer>();
foreach (var service in serviceUrls)
{
    foreach (var url in service.Value)
    {
        await loadBalancer.RegisterInstanceAsync(service.Key, new ServiceInstance
        {
            ServiceName = service.Key,
            BaseUrl = url,
            IsHealthy = true
        });
    }
}


if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

// Logging startup info
Console.WriteLine(" API Gateway started successfully!");
Console.WriteLine($" Kafka Bootstrap: {builder.Configuration["Kafka:BootstrapServers"] ?? "localhost:9092"}");
Console.WriteLine($" Rate Limit: 100 requests per minute");
Console.WriteLine($" Listening on: {builder.Configuration["ASPNETCORE_URLS"] ?? "http://localhost:5000"}");

app.Run();
