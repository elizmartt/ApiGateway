var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapPost("/api/notifications/send", () =>
{
    Console.WriteLine("NotificationService received /api/notifications/send");
    return Results.Ok(new
    {
        status = "sent",
        timestamp = DateTime.UtcNow
    });
});

app.Run("http://localhost:7040");
