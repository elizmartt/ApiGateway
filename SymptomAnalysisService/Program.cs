var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapPost("/api/ai/symptom/check", () =>
{
    Console.WriteLine("SymptomAnalysisService received /api/ai/symptom/check");
    return Results.Ok(new
    {
        symptoms = "Hardcoded symptom result",
        probability = 0.75
    });
});

app.Run("http://localhost:7020");
