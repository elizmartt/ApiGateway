var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapPost("/api/audit/log", () =>
{
    Console.WriteLine("AuditService received /api/audit/log");
    return Results.Ok(new
    {
        logged = true,
        message = "Audit log hardcoded",
        time = DateTime.UtcNow
    });
});

app.Run("http://localhost:7050");
