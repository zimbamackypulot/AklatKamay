using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AklatKamay.Api.Data;

public sealed class AppUser : IdentityUser
{
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public bool IsDisabled { get; set; }
}

/// <summary>Holds accounts only. Documents and text are never stored.</summary>
public sealed class AppDb(DbContextOptions<AppDb> options) : IdentityDbContext<AppUser>(options);
