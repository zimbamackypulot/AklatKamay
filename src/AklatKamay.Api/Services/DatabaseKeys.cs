using System.Xml.Linq;
using AklatKamay.Api.Data;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;

namespace AklatKamay.Api.Services;

/// <summary>Keeps the keys that sign login cookies in the database, so a restart does not log everyone out.</summary>
public sealed class DatabaseKeys(IServiceScopeFactory scopes) : IXmlRepository
{
    private const string Prefix = "key:";

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var scope = scopes.CreateScope();
        var rows = scope.ServiceProvider.GetRequiredService<AppDb>().Database
            .SqlQueryRaw<string>("SELECT v AS \"Value\" FROM appstate WHERE k LIKE {0}", Prefix + "%").ToList();
        return [.. rows.Select(XElement.Parse)];
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDb>().Database.ExecuteSqlRaw(
            "INSERT INTO appstate (k, v, n, expires) VALUES ({0}, {1}, 0, {2})",
            Prefix + Guid.NewGuid().ToString("N"), element.ToString(SaveOptions.DisableFormatting), long.MaxValue);
    }
}
