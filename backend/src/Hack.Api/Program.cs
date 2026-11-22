using Hack.Api.Hubs;

DotNetEnv.Env.TraversePath().Load(); // ищет .env вверх до корня репо

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins("http://localhost:5173")
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();
app.UseCors();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapHub<MarketHub>("/hubs/market");
app.Run();