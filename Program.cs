using ApiGateway.Adapters.Inbound.Http.Controllers;
using ApiGateway.Adapters.Outbound.Http;
using ApiGateway.Adapters.Outbound.Messaging;
using ApiGateway.Adapters.Outbound.RateLimiting;
using ApiGateway.Core.Services;
using ApiGateway.Ports;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

<<<<<<< HEAD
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
=======
builder.Services.AddHttpClient();

builder.Services.AddSingleton<IRateLimiter>(provider => 
    new InMemoryRateLimiter(requestsPerMinute: 100));


>>>>>>> ce675c92c303c44d8e6f3b912470334de5e76b7f
builder.Services.AddSingleton<IMessagePublisher>(provider =>
{
    var kafkaBootstrapServers = builder.Configuration["Kafka:BootstrapServers"]
        ?? "localhost:9092";
    return new KafkaMessagePublisher(kafkaBootstrapServers);
});

<<<<<<< HEAD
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
builder.Services.AddScoped<IDownstreamService>(provider =>
{
    var httpClientFactory = provider.GetRequiredService<IHttpClientFactory>();

    var serviceUrls = new Dictionary<string, List<string>>
=======

builder.Services.AddScoped<IDownstreamService>(provider =>
{
    var httpClient = provider.GetRequiredService<HttpClient>();
    

    var serviceUrls = new Dictionary<string, string>
>>>>>>> ce675c92c303c44d8e6f3b912470334de5e76b7f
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

    return new LoadBalancedHttpDownstreamService(
        httpClientFactory.CreateClient(nameof(LoadBalancedHttpDownstreamService)),
        provider.GetRequiredService<ILoadBalancer>(),
        provider.GetRequiredService<IHealthChecker>(),
        serviceUrls
    );
});

<<<<<<< HEAD
// -------------------------------
// CORE DOMAIN SERVICE
// -------------------------------
=======

>>>>>>> ce675c92c303c44d8e6f3b912470334de5e76b7f
builder.Services.AddScoped<GatewayService>();

var app = builder.Build();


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
