var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// Simple GET endpoint
app.MapGet("/api/diagnosis/test", () =>
{
    Console.WriteLine("DiagnosisService received /api/diagnosis/test");
    return Results.Json(new
    {
        service = "DiagnosisService",
        message = "Diagnosis test OK",
        timestamp = DateTime.UtcNow
    });
});

// Simple POST endpoint
app.MapPost("/api/diagnosis/analyze", () =>
{
    Console.WriteLine("DiagnosisService received /api/diagnosis/analyze");
    return Results.Json(new
    {
        result = "Hardcoded diagnosis result",
        processed = DateTime.UtcNow
    });
});

// Force Kestrel to run ONLY on this port
app.Run("http://localhost:7001");
