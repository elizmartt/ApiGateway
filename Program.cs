using ApiGateway.Adapters.Outbound.Http;
using ApiGateway.Adapters.Outbound.Messaging;
using ApiGateway.Adapters.Outbound.RateLimiting;
using ApiGateway.Core.Services;
using ApiGateway.Ports;

var builder = WebApplication.CreateBuilder(args);

// Controllers
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// HttpClient for outbound calls
builder.Services.AddHttpClient();

// RateLimiter – your constructor takes ONLY (int requestsPerMinute)
builder.Services.AddSingleton<IRateLimiter>(_ =>
    new InMemoryRateLimiter(100)
);

// Kafka publisher (your real interface needs PublishAsync and PublishEventAsync<T>)  
// Adjust the constructor only if needed. Your provided interface is fine.
builder.Services.AddSingleton<IMessagePublisher>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var bootstrap = config["Kafka:BootstrapServers"] ?? "localhost:9092";
    return new KafkaMessagePublisher(bootstrap);
});

// Load balancer
builder.Services.AddSingleton<ILoadBalancer, RoundRobinLoadBalancer>();

// Downstream service
builder.Services.AddScoped<IDownstreamService, HttpDownstreamService>();

// Core domain service
builder.Services.AddScoped<GatewayService>();
builder.Services.AddScoped<IGatewayService, GatewayService>();

var app = builder.Build();

// Pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

Console.WriteLine("API Gateway running...");
Console.WriteLine($"Kafka Bootstrap: {builder.Configuration["Kafka:BootstrapServers"]}");

app.Run();
