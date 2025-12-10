var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapGet("/api/doctor/list", () =>
{
    Console.WriteLine("DoctorService received /api/doctor/list");
    return Results.Ok(new[]
    {
        new { id = 1, name = "Dr. Hardcoded One" },
        new { id = 2, name = "Dr. Hardcoded Two" }
    });
});

app.MapPost("/api/doctor/assign", () =>
{
    Console.WriteLine("DoctorService received /api/doctor/assign");
    return Results.Ok(new { status = "assigned", timestamp = DateTime.UtcNow });
});

app.Run("http://localhost:7002");
