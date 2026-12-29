using System.Security.Claims;
using System.Text;
using GtaConnect.Api.Common;
using GtaConnect.Api.Hubs;
using GtaConnect.Api.Middleware;
using GtaConnect.Application;
using GtaConnect.Infrastructure;
using GtaConnect.Infrastructure.Auth;
using GtaConnect.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

const string FrontendCorsPolicy = "FrontendCorsPolicy";
const string ChatHubPath = "/hubs/chat";
var supportedCultures = new[] { "pt-BR", "en" };

var builder = WebApplication.CreateBuilder(args);
var frontendUrl = builder.Configuration["FrontendUrl"] is { Length: > 0 } configuredUrl ? configuredUrl : "http://localhost:4200";

// Add services to the container.

builder.Services.AddControllers();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Registra AuthOptions com o valor de FrontendUrl do appsettings.
// Feito aqui (API/Program.cs) para manter Application sem dependencia de IConfiguration.
builder.Services.Configure<GtaConnect.Application.Common.AuthOptions>(options =>
{
    options.FrontendUrl = frontendUrl;
    options.ModeratorEmails = builder.Configuration.GetSection("ModeratorEmails").Get<string[]>() ?? [];
});

// Registrado aqui (não em AddInfrastructure) porque a implementação depende de
// IHubContext<ChatHub>, que só existe na Api.
builder.Services.AddScoped<GtaConnect.Application.Common.Interfaces.INotificationPusher, GtaConnect.Api.Hubs.SignalRNotificationPusher>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

// As opções do JwtBearer dependem de JwtSettings (já registrado e validado em AddInfrastructure).
// Configure<TDep> resolve essa dependência via DI só quando o middleware realmente precisar
// dela, em vez de ler a configuração de novo diretamente aqui.
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtSettings>>((bearerOptions, jwtSettingsOptions) =>
    {
        var jwtSettings = jwtSettingsOptions.Value;
        bearerOptions.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
        };

        // WebSocket do navegador não permite header Authorization customizado — o cliente
        // SignalR manda o token via query string (?access_token=...) só pro path do hub.
        bearerOptions.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments(ChatHubPath))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = ValidateSessionAsync,
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddSignalR(options => options.AddFilter<SessionHubFilter>());
builder.Services.AddSingleton<IUserIdProvider, ChatHubUserIdProvider>();

builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
    {
        policy.WithOrigins(frontendUrl)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddApiRateLimiting(builder.Configuration);

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>();

builder.Services.AddLocalization();
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.SetDefaultCulture("pt-BR")
        .AddSupportedCultures(supportedCultures)
        .AddSupportedUICultures(supportedCultures);
});

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "GTA Connect API", Version = "v1" });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Informe apenas o token JWT (sem o prefixo 'Bearer ').",
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
    });
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRequestLocalization();

app.UseExceptionHandler();

app.UseHttpsRedirection();

// wwwroot/uploads pode não existir ainda (num clone limpo do repo, ou antes do primeiro
// upload de avatar) — PhysicalFileProvider exige que a pasta já exista na hora de construir,
// então garantimos isso aqui antes de configurar o middleware de arquivos estáticos.
var webRootPath = app.Environment.WebRootPath is { Length: > 0 }
    ? app.Environment.WebRootPath
    : Path.Combine(app.Environment.ContentRootPath, "wwwroot");
var uploadsPath = Path.Combine(webRootPath, "uploads");
Directory.CreateDirectory(uploadsPath);

app.UseStaticFiles(new StaticFileOptions
{
    RequestPath = "/uploads",
    FileProvider = new PhysicalFileProvider(uploadsPath),
    ContentTypeProvider = new FileExtensionContentTypeProvider(new Dictionary<string, string>
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
    }),
    ServeUnknownFileTypes = false,
    // Impede o navegador de "adivinhar" outro tipo a partir do conteúdo enviado pelo usuário.
    OnPrepareResponse = context => context.Context.Response.Headers.XContentTypeOptions = "nosniff",
});

app.UseCors(FrontendCorsPolicy);

app.UseAuthentication();
// Depois da autenticação para contar por usuário, e não por IP, quem está logado.
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapHub<ChatHub>(ChatHubPath);
app.MapHealthChecks("/health");

app.Run();

static async Task ValidateSessionAsync(TokenValidatedContext context)
{
    var services = context.HttpContext.RequestServices;
    var user = context.Principal!;

    var isValid = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
        && await services.GetRequiredService<SessionValidator>().IsValidAsync(
            userId, user.FindFirstValue(SessionValidator.SecurityStampClaim), context.HttpContext.RequestAborted);

    // Quem saiu da lista de moderadores perde o acesso sem esperar o token expirar.
    if (isValid && user.IsInRole("Moderator"))
    {
        var moderatorEmails = services.GetRequiredService<IOptions<GtaConnect.Application.Common.AuthOptions>>().Value.ModeratorEmails;
        isValid = moderatorEmails.Contains(user.FindFirstValue(ClaimTypes.Email), StringComparer.OrdinalIgnoreCase);
    }

    if (!isValid)
    {
        context.Fail("Sessão encerrada.");
    }
}
