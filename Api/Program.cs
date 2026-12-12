using System.Threading.RateLimiting;
using Core.Entities.EmailModels;
using Core.Interfaces;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Behind Azure App Service the real client IP is in X-Forwarded-For. Only trust the
// right-most value (the one the Azure front end appended); anything further left is
// client-supplied and could be spoofed to dodge the per-IP rate limit.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

// Rate limiting for the mail endpoints (POST /Email/*, except the keep-alive ping and
// CORS preflights): 10 requests per IP per hour and 200 in total per day, which stays
// well under Gmail's ~500/day sending limit. Invalid requests count too, because the
// limiter runs before model validation.
const int MailPerIpPerHour = 10;
const int MailPerDay = 200;

static bool IsMailRequest(HttpContext context) =>
    !HttpMethods.IsOptions(context.Request.Method) &&
    context.Request.Path.StartsWithSegments("/Email", StringComparison.OrdinalIgnoreCase) &&
    !context.Request.Path.StartsWithSegments("/Email/setalive", StringComparison.OrdinalIgnoreCase);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    var perIp = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        IsMailRequest(context)
            ? RateLimitPartition.GetFixedWindowLimiter(
                "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = MailPerIpPerHour,
                    Window = TimeSpan.FromHours(1),
                    QueueLimit = 0,
                })
            : RateLimitPartition.GetNoLimiter("none"));

    var perDay = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        IsMailRequest(context)
            ? RateLimitPartition.GetFixedWindowLimiter(
                "all",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = MailPerDay,
                    Window = TimeSpan.FromDays(1),
                    QueueLimit = 0,
                })
            : RateLimitPartition.GetNoLimiter("none"));

    options.GlobalLimiter = PartitionedRateLimiter.CreateChained(perIp, perDay);
});

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var dbPath = builder.Environment.IsDevelopment()
    ? Path.Combine("Data", "highscores.db") 
    : Path.Combine(
        Environment.GetEnvironmentVariable("HOME") ?? string.Empty,
        "data", 
        "highscores.db");

// Ensure directory exists
var directory = Path.GetDirectoryName(dbPath);
if (!Directory.Exists(directory) && !string.IsNullOrEmpty(directory))
{
    Directory.CreateDirectory(directory);
}

// Register DbContext
builder.Services.AddDbContext<JsDbContext>(options =>
    options.UseSqlite($"Data Source={dbPath}"));

builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("EmailSettings"));
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowSpecificOrigin",
        builder =>
        {
            builder.AllowAnyMethod().AllowAnyHeader().WithOrigins(
                "https://amonmcduul.github.io", "https://scholsdev.azurewebsites.net", "https://flamsoft.nl", "https://flamsoft.netlify.app", "https://flamsoft.info")
            .AllowCredentials();
        });
});

var app = builder.Build();

// Must run first, so RemoteIpAddress is the real client IP for everything after it.
app.UseForwardedHeaders();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    app.UseCors(builder =>
    {
        // this should be configured on the host. See App service > CORS. Values set here must only be used for localhost.
        builder.AllowAnyMethod().AllowAnyHeader().WithOrigins(
            "http://localhost:4200", "http://localhost:4201")
        .AllowCredentials();
    });
}

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    var dbContext = services.GetRequiredService<JsDbContext>();

    try
    {
        if (dbContext.Database.IsSqlite())
        {
            logger.LogInformation("Applying migrations...");
            dbContext.Database.Migrate();
            logger.LogInformation("Migrations applied successfully");
        }
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while migrating the database");
        throw;
    }
}

app.UseRouting();

app.UseCors("AllowSpecificOrigin");

// After CORS, so a 429 still carries CORS headers and the browser can read it.
app.UseRateLimiter();

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
