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

builder.Services.AddHttpClient();

builder.Services.AddSingleton<IRateLimiter>(provider => 
    new InMemoryRateLimiter(requestsPerMinute: 100));


builder.Services.AddSingleton<IMessagePublisher>(provider =>
{
    var kafkaBootstrapServers = builder.Configuration["Kafka:BootstrapServers"] 
        ?? "localhost:9092";
    return new KafkaMessagePublisher(kafkaBootstrapServers);
});


builder.Services.AddScoped<IDownstreamService>(provider =>
{
    var httpClient = provider.GetRequiredService<HttpClient>();
    

    var serviceUrls = new Dictionary<string, string>
    {
        ["WeatherService"] = builder.Configuration["Services:WeatherService"] 
            ?? "http://localhost:5001",
        ["UserService"] = builder.Configuration["Services:UserService"] 
            ?? "http://localhost:5002"
    };
    
    return new HttpDownstreamService(httpClient, serviceUrls);
});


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

Console.WriteLine(" API Gateway started successfully!");
Console.WriteLine($" Kafka Bootstrap: {builder.Configuration["Kafka:BootstrapServers"] ?? "localhost:9092"}");
Console.WriteLine($" Rate Limit: 100 requests per minute");
Console.WriteLine($" Listening on: {builder.Configuration["ASPNETCORE_URLS"] ?? "http://localhost:5000"}");

app.Run();
