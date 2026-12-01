using AutoMapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using NLog;
using NwCodeFirstMVC.Data;
using NWCodeFirstMVC.Api.Configurations;
using NWCodeFirstMVC.Api.Converters;
using NWCodeFirstMVC.Domain;
using NWCodeFirstMVC.Domain;
using NWCodeFirstMVC.Domain.Contracts;
using NWCodeFirstMVC.Domain.Contracts;
using NWCodeFirstMVC.Infrastructure;
using NWCodeFirstMVC.Infrastructure.Mapping;
using NWCodeFirstMVC.Infrastructure.Repositories;
using NWCodeFirstMVC.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

// If the deployment platform (e.g. Railway) provides a PORT environment variable,
// bind the web host to that port. Locally the app will continue to use launchSettings.json / Kestrel defaults.
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrEmpty(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

// WHAT: Registers the Postgres database (PgNwContext) so services and controllers can use it
// WHY:  Without the database setup, any endpoint that reads or saves data would fail
// HOW:  AddDbContext<T> is a generic method; we plug in PgNwContext and point it at
//       Npgsql using the "DefaultConnection" string from appsettings / Railway variables
builder.Services.AddDbContext<PgNwContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new DateOnlyJsonConverter());
        options.JsonSerializerOptions.Converters.Add(new NullableDateOnlyJsonConverter());
    });

// WHAT: Sets a CORS policy named "AllowAll" that lets any website call this API
// WHY:  Angular (Firebase) runs on a different web address than the API (Railway).
//       Browsers block those cross-site calls unless the API says they're allowed.
// HOW:  AllowAnyOrigin / AnyHeader / AnyMethod = no limits. Fine for learning;
//       week 7 locks this down to just the Firebase site.
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", b => b
        .AllowAnyHeader()
        .AllowAnyOrigin()
        .AllowAnyMethod());
});

builder.Services.AddEndpointsApiExplorer();
// WHAT: Adds an "Authorize" button to Swagger so you can test [Authorize] endpoints
// WHY:  Without it, Swagger can't send your JWT, so protected endpoints return 401
// HOW:  Tells Swagger the API uses "Bearer <token>" in the Authorization header

// WHAT: Registers each service: "when someone asks for the interface, give them this class"
// WHY:  Controllers ask for interfaces (IProductService), not classes, so the
//       real class can be swapped (e.g. for a fake one in tests) without changing them
// HOW:  AddScoped = new object per request; AddSingleton = one object for the whole app
//       (more on these in session 3)
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste your JWT token (no 'Bearer ' needed)"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// WHAT: Turns on AutoMapper, which copies entity values into DTOs automatically
// WHY:  Saves writing dto.Name = product.Name by hand for every field
// HOW:  GetAssemblies() scans the app and finds every mapping profile (like ProductMappingProfile)
builder.Services.AddScoped<ILoginService, LoginService>();
builder.Services.AddScoped<IOrderHistory, OrderHistoryService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
//builder.Services.AddScoped<IEmployeeService, EmployeeService>();
//builder.Services.AddScoped<IEmployeeTerritoryMap, EmployeeTerritoryMapService>();
builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericService<>));
builder.Services.AddScoped<ProductRepository>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.Configure<GoogleAuthOptions>(builder.Configuration.GetSection("GoogleAuth"));
builder.Services.AddHttpClient<IGoogleAuthService, GoogleAuthService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<IInvoiceService, InvoiceService>();
builder.Services.AddScoped<ICsvService, CsvService>();
builder.Services.AddScoped<NWCodeFirstMVC.Api.Agents.RestockAgent>();
builder.Services.AddSingleton<ITokenService, TokenService>();


builder.Services.AddAutoMapper(typeof(MapperConfig));
builder.Services.AddAutoMapper(typeof(ProductMappingProfile));
builder.Services.AddAutoMapper(AppDomain.CurrentDomain.GetAssemblies());
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // keep claim names like "email" as-is
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Convert.FromBase64String(builder.Configuration["Jwt:Key"]!))
        };
    });

builder.Services.AddAuthorization();

// WHAT: Sets up NLog: Info+ goes to the console, Debug+ goes to file.txt
// WHY:  Logs are how you find out what went wrong, especially on Railway where you can't debug
// HOW:  FilterMinLevel = "this level and anything more serious"
NLog.LogManager.Setup().LoadConfiguration(builder =>
{
    builder.ForLogger().FilterMinLevel(NLog.LogLevel.Info).WriteToConsole();
    builder.ForLogger().FilterMinLevel(NLog.LogLevel.Debug).WriteToFile(fileName: "file.txt");
});

// WHAT: Builds the app, then sets the order every request passes through
// WHY:  Order matters: e.g. we must know WHO you are before checking what you're ALLOWED to do
// HOW:  Each app.Use... is a station; MapControllers() hands the request to a controller; Run() starts the server
var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();
app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();
app.UseStaticFiles();


// Minimal hosting model requires MapControllers(), NOT UseEndpoints()
app.MapControllers();

app.Run();
