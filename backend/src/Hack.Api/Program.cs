using Hack.Api.Hubs;
using Hack.Cassandra;
using Hack.Cassandra.Auth;

DotNetEnv.Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins("http://localhost:5173")
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddCassandra(builder.Configuration);

var app = builder.Build();
app.UseCors();
app.MapGet("/api/health", (CassandraSession session) =>
    Results.Ok(new { status = "ok", cassandraAuth = session.IsAuthenticated }));
app.MapHub<MarketHub>("/hubs/market");
app.Run();
