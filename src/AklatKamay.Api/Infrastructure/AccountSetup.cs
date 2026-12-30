using AklatKamay.Api.Data;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.Infrastructure;

public static class AccountSetup
{
    public const string AdminPolicy = "Admin";

    public static void AddAccounts(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var config = builder.Configuration;
        services.Configure<AdminOptions>(config.GetSection("Admin"));
        services.Configure<EmailOptions>(config.GetSection("Email"));
        services.Configure<AppOptions>(config.GetSection("App"));
        services.AddSingleton<IAccountEmail, SmtpAccountEmail>();
        services.AddSingleton<CaptchaService>();
        services.AddSingleton<EmailCodes>();

        services.AddDbContext<AppDb>((sp, db) =>
        {
            var path = sp.GetRequiredService<IOptions<AppOptions>>().Value.DatabasePath;
            path = Path.GetFullPath(path, builder.Environment.ContentRootPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            db.UseSqlite($"Data Source={path};Pooling=False");
        });

        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = AccountRules.MinPassword;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDb>()
            .AddSignInManager()
            .AddPasswordValidator<GuessablePasswordValidator>()
            .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));
        // How quickly a disabled or changed account loses its existing sessions.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = "aklatkamay.auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            o.ExpireTimeSpan = TimeSpan.FromDays(14);
            o.SlidingExpiration = true;
            // This is an API: answer with a status code, not a redirect to a page.
            o.Events.OnRedirectToLogin = context => Status(context.Response, StatusCodes.Status401Unauthorized);
            o.Events.OnRedirectToAccessDenied = context => Status(context.Response, StatusCodes.Status403Forbidden);
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(AdminPolicy, p => p.RequireRole(AccountRules.AdminRole));
    }

    /// <summary>Rejects API writes that did not come from this app's own pages.</summary>
    public static void UseClientHeaderCheck(this WebApplication app) => app.Use(async (context, next) =>
    {
        var request = context.Request;
        if (request.Path.StartsWithSegments("/api")
            && !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) && !HttpMethods.IsOptions(request.Method)
            && !request.Headers.ContainsKey(ApiHeaders.Client))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(Result<object>.Fail("That request is not allowed."));
            return;
        }

        await next(context);
    });

    /// <summary>Creates the database, and the admin account named in settings.</summary>
    public static async Task InitialiseAccountsAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<AppDb>().Database.EnsureCreatedAsync();

        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync(AccountRules.AdminRole)) await roles.CreateAsync(new(AccountRules.AdminRole));

        var admin = services.GetRequiredService<IOptions<AdminOptions>>().Value;
        if (string.IsNullOrWhiteSpace(admin.Email) || string.IsNullOrEmpty(admin.Password)) return;

        var logger = services.GetRequiredService<ILogger<Program>>();
        var users = services.GetRequiredService<UserManager<AppUser>>();
        var existing = await users.FindByEmailAsync(admin.Email);
        if (existing is not null)
        {
            // Never promote an account someone else may have registered.
            if (!await users.IsInRoleAsync(existing, AccountRules.AdminRole))
                logger.LogWarning("Admin:Email belongs to a customer account, so no admin was created. Use another address.");
            return;
        }

        var user = new AppUser
        {
            UserName = admin.Email, Email = admin.Email, Name = admin.Name, EmailConfirmed = true,
            CreatedAt = services.GetRequiredService<TimeProvider>().GetUtcNow()
        };
        var created = await users.CreateAsync(user, admin.Password);
        if (created.Succeeded) await users.AddToRoleAsync(user, AccountRules.AdminRole);
        else logger.LogError("Could not create the admin account: {Errors}", string.Join(" ", created.Errors.Select(e => e.Description)));
    }

    private static Task Status(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }
}
