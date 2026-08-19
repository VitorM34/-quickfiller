var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddQuickFillerInfrastructure();

var app = builder.Build();

app.MapGet("/healthz", () => Results.Ok());
app.MapControllers();

app.Run();
