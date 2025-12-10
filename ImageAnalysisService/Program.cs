var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapPost("/api/ai/image/analyze", () =>
{
    Console.WriteLine("ImageAnalysisService received /api/ai/image/analyze");
    return Results.Ok(new
    {
        analysis = "Hardcoded image analysis result",
        confidence = 0.98
    });
});

app.Run("http://localhost:7010");
