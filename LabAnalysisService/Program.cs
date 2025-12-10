var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapPost("/api/ai/lab/analyze", () =>
{
    Console.WriteLine("LabAnalysisService received /api/ai/lab/analyze");
    return Results.Ok(new
    {
        labResult = "Hardcoded lab result",
        value = 123,
        unit = "mg/dL"
    });
});

app.Run("http://localhost:7030");
