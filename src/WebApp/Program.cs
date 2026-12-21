using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using WebApp.Data;
using WebApp.Models;
using WebApp.Services.Interfaces;
using WebApp.Services.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireClaim(ClaimTypes.NameIdentifier)
        .Build();
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Set ConnectionStrings__DefaultConnection to a PostgreSQL connection string.");
}

builder.Services.AddDbContext<AppDbContext>(x => x.UseNpgsql(connectionString));

builder.Services.AddDataProtection()
    .SetApplicationName("WebApp")
    .PersistKeysToDbContext<AppDbContext>();

builder.Services.AddIdentity<User, IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();


builder.Services.ConfigureApplicationCookie(options => options.LoginPath = "/Account/Login");

builder.Services.AddScoped<IUserService, UserService>();
var app = builder.Build();
var publicDemo = app.Configuration.GetValue<bool>("PublicDemo");

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    if (!publicDemo) app.UseHsts();
}

if (!publicDemo) app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

if (publicDemo)
{
    // Do not accept credentials or process changes on the HTTP demo.
    app.Use(async (context, next) =>
    {
        var request = context.Request;
        var action = context.GetEndpoint()?.Metadata
            .GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>();
        var isPublicPage = (action?.ControllerName, action?.ActionName) is
            ("Home", "Index" or "Privacy" or "Error") or ("Post", "Details");
        var isProbe = request.Path == "/health/live" || request.Path == "/health/ready";
        if ((!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)) ||
            !(isPublicPage || isProbe))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        request.Headers.Remove("Cookie");
        await next();
    });
}

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok()).AllowAnonymous();
app.MapGet("/health/ready", async (AppDbContext db, CancellationToken cancellationToken) =>
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(TimeSpan.FromSeconds(2));
    return await db.Database.CanConnectAsync(timeout.Token)
        ? Results.Ok()
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

public partial class Program { }
