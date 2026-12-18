var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "ok", stage = "bootstrap", database = "not-verified" }));
app.Run();
