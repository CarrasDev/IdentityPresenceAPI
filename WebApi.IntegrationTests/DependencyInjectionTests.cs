using Data.Persistence;
using Data.Repositories;
using Domain;
using Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WebApi.IntegrationTests;

public class DependencyInjectionTests : ApiTestBase
{
    [Fact]
    public async Task Host_ResolvesRealRepositoriesAndScopedSqlServerContexts()
    {
        await using var first = CreateScope();
        await using var second = CreateScope();
        var services = first.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", db.Database.ProviderName);
        Assert.Same(db, services.GetRequiredService<ApplicationDbContext>());
        Assert.NotSame(db, second.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        Assert.IsType<PersonRepository>(services.GetRequiredService<IRepository<PersonEntity, Guid>>());
        Assert.IsType<PersonRepository>(services.GetRequiredService<ICodeRepository<PersonEntity>>());
        Assert.IsType<VisitRepository>(services.GetRequiredService<IRepository<VisitEntity, Guid>>());
        Assert.IsType<VisitRepository>(services.GetRequiredService<IVisitRepository<VisitEntity>>());
        Assert.Empty(await db.Persons.ToArrayAsync());
        Assert.Empty(await db.Visits.ToArrayAsync());
    }
}
