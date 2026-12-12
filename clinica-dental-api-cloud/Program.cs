using System.Text;
using clinica_dental_api_cloud.Conventions;
using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Errors;
using clinica_dental_api_cloud.OpenApi;
using clinica_dental_api_cloud.Options;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

const string corsPolicy = "FrontendCorsPolicy";

// Con --dispatch-notifications el proceso no levanta el servidor web: envía las notificaciones vencidas y termina
// (el job programado de Azure). El argumento se quita para que no llegue a la configuración
var runNotificationJob = args.Contains(NotificationJob.Argument);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != NotificationJob.Argument).ToArray());
var configuration = builder.Configuration;

// Get the connection string from the configuration
var connectionString = configuration.GetConnectionString("ClinicaDental")
                       ?? throw new InvalidOperationException(
                           "Falta la cadena de conexión 'ClinicaDental'. Defina ConnectionStrings__ClinicaDental.");

builder.Services.AddDbContext<ClinicaDbContext>(options => options.UseNpgsql(connectionString));

// Correos de las citas (Email__* y Notifications__*)
var notificationOptions = builder.Services.AddNotificationDelivery(configuration, requireSmtp: runNotificationJob);

if (runNotificationJob)
{
    // Solo la base y el correo: el job no necesita JWT, CORS ni controladores
    await using var jobApp = builder.Build();
    Environment.ExitCode = await NotificationJob.RunAsync(jobApp.Services);
    return;
}

// Every controller answers under /api/v1/...
builder.Services.AddControllers(options =>
        options.Conventions.Add(new GlobalRoutePrefixConvention("api/v1")))
    // Las fechas de las respuestas salen en hora de Costa Rica (-06:00), no en UTC
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new ClinicDateTimeJsonConverter()));

// Consistent error responses (RFC 7807)
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        if (context.ProblemDetails is HttpValidationProblemDetails)
            context.ProblemDetails.Title = "Hay datos inválidos en la solicitud.";
    };
});

// CORS limited to the configured origins
var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddPolicy(corsPolicy, policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// JWT authentication
var jwtSection = configuration.GetSection(JwtOptions.SectionName);
var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwtOptions.Key))
    throw new InvalidOperationException("Falta la clave JWT. Defina Jwt__Key.");
if (string.IsNullOrWhiteSpace(jwtOptions.Issuer))
    throw new InvalidOperationException("Falta el emisor JWT. Defina Jwt__Issuer.");
if (string.IsNullOrWhiteSpace(jwtOptions.Audience))
    throw new InvalidOperationException("Falta la audiencia JWT. Defina Jwt__Audience.");
// HMAC-SHA256 exige una clave de al menos 256 bits; con una más corta el API arrancaría y fallaría en el primer login
if (Encoding.UTF8.GetByteCount(jwtOptions.Key) < 32)
    throw new InvalidOperationException("La clave JWT es muy corta. Jwt__Key debe tener al menos 32 bytes.");
if (jwtOptions.ExpiresInMinutes <= 0)
    throw new InvalidOperationException("Jwt__ExpiresInMinutes debe ser mayor que cero.");

builder.Services.Configure<JwtOptions>(jwtSection);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            NameClaimType = AuthClaims.Subject,
            RoleClaimType = AuthClaims.Role,
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        // Un token firmado no basta: si la cuenta se desactivó o cambió de rol después de emitirlo, la sesión termina
        // aquí (401) para todos los endpoints. Cuesta una consulta por llave primaria en cada request con token
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var db = context.HttpContext.RequestServices.GetRequiredService<ClinicaDbContext>();
                var role = context.Principal?.FindFirst(AuthClaims.Role)?.Value;
                var isValid = long.TryParse(context.Principal?.FindFirst(AuthClaims.Subject)?.Value, out var userId)
                              && await db.Users.AnyAsync(u => u.IdUser == userId
                                                              && u.Status == RecordStatus.Active
                                                              && u.IdRoleNavigation.Name == role,
                                  context.HttpContext.RequestAborted);
                if (!isValid)
                    context.Fail("La sesión ya no es válida.");
            }
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<ICatalogService, CatalogService>();
builder.Services.AddScoped<IPatientService, PatientService>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<IMedicalRecordService, MedicalRecordService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IDentistAdminService, DentistAdminService>();

// Envía las notificaciones desde el API mientras está encendido (las de las citas que se acaban de guardar, en segundos)
if (notificationOptions.Enabled)
    builder.Services.AddHostedService<NotificationWorker>();

// Expected errors (400/403/404/409) thrown by the services become ProblemDetails
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// En Azure el HTTPS termina en el ingress de Container Apps, que reenvía por HTTP. Con estos encabezados el API
// recupera el esquema original (por ejemplo, para el Location de un 201) y la IP del cliente.
// El ingress no tiene una IP fija, así que no se puede limitar por proxy conocido: se confía porque el contenedor solo
// se alcanza a través de él. ForwardLimit queda en 1 (su valor por defecto): se toma solo el último valor, el que
// agrega el ingress, y no los que el cliente haya puesto antes en X-Forwarded-For.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// OpenAPI with the Bearer scheme so Scalar shows the token field
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
    options.AddOperationTransformer<BearerSecuritySchemeTransformer>();

    // Sin "servers", Scalar usa la dirección de la página. Detrás del ingress de Azure el API recibe HTTP,
    // y si el documento anunciara http:// el navegador bloquearía las pruebas desde la página HTTPS
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Servers = [];
        return Task.CompletedTask;
    });
});

var app = builder.Build();

// Primero: los demás middleware ya deben ver el esquema y la IP reales
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();

// La documentación queda disponible en todos los entornos (el enunciado la pide en el despliegue)
// y bajo /api/, igual que el resto del API
const string openApiRoute = "/api/openapi/{documentName}.json";
app.MapOpenApi(openApiRoute);
app.MapScalarApiReference("/api/scalar", options =>
{
    options.Title = "Clinica Dental API";
    options.OpenApiRoutePattern = openApiRoute;
    options.Theme = ScalarTheme.DeepSpace;
    options.ForceThemeMode = ThemeMode.Dark;
    options.AddPreferredSecuritySchemes(BearerSecuritySchemeTransformer.SchemeName);
});

// En Azure el HTTPS termina en el ingress y el contenedor solo recibe HTTP por el puerto 8080
if (app.Environment.IsDevelopment())
    app.UseHttpsRedirection();

app.UseCors(corsPolicy);
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();