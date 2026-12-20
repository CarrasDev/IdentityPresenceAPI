using Data;
using Data.Persistence;
using Data.Repositories;
using Domain;
using Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Data.integrationTests;

public class ConfigurationTests
{
    private const string ConnectionString = "Server=(localdb)\\mssqllocaldb;Database=DataConfigurationOnly;Trusted_Connection=True";

    [Fact]
    public void AddData_RegistersSqlServerContextAndScopedRepositories()
    {
        var services = new ServiceCollection();
        services.AddData(ConnectionString);

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();
        var first = firstScope.ServiceProvider;
        var context = first.GetRequiredService<ApplicationDbContext>();

        Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", context.Database.ProviderName);
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(context.Database.GetConnectionString());
        Assert.Equal("(localdb)\\mssqllocaldb", connection.DataSource);
        Assert.Equal("DataConfigurationOnly", connection.InitialCatalog);
        Assert.True(connection.IntegratedSecurity);
        Assert.Same(context, first.GetRequiredService<ApplicationDbContext>());
        Assert.NotSame(context, secondScope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        Assert.IsType<PersonRepository>(first.GetRequiredService<IRepository<PersonEntity, Guid>>());
        Assert.IsType<PersonRepository>(first.GetRequiredService<ICodeRepository<PersonEntity>>());
        Assert.IsType<VisitRepository>(first.GetRequiredService<IRepository<VisitEntity, Guid>>());
        Assert.IsType<VisitRepository>(first.GetRequiredService<IVisitRepository<VisitEntity>>());
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services, x => x.ServiceType == typeof(IRepository<PersonEntity, Guid>)).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services, x => x.ServiceType == typeof(ICodeRepository<PersonEntity>)).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services, x => x.ServiceType == typeof(IRepository<VisitEntity, Guid>)).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services, x => x.ServiceType == typeof(IVisitRepository<VisitEntity>)).Lifetime);
    }

    [Fact]
    public void Model_ConfiguresPersonIndexAndVisitRelationship()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(ConnectionString).Options;
        using var context = new ApplicationDbContext(options);
        var person = context.Model.FindEntityType(typeof(PersonEntity));
        var visit = context.Model.FindEntityType(typeof(VisitEntity));
        Assert.NotNull(person);
        Assert.NotNull(visit);
        Assert.Equal("Persons", person.GetTableName());
        Assert.Equal("Visits", visit.GetTableName());
        Assert.Equal(20, person.FindProperty(nameof(PersonEntity.Code))!.GetMaxLength());
        Assert.Contains(person.GetIndexes(), index => index.IsUnique && index.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(PersonEntity.Code) }));
        var foreignKey = Assert.Single(visit.GetForeignKeys());
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Equal(typeof(PersonEntity), foreignKey.PrincipalEntityType.ClrType);
        Assert.Equal(nameof(VisitEntity.PersonId), Assert.Single(foreignKey.Properties).Name);
        Assert.Equal("GETUTCDATE()", person.FindProperty("CreateAt")!.GetDefaultValueSql());
        Assert.Equal("GETUTCDATE()", person.FindProperty("UpdateAt")!.GetDefaultValueSql());
        Assert.Equal("GETUTCDATE()", visit.FindProperty("CreateAt")!.GetDefaultValueSql());
        Assert.Equal("GETUTCDATE()", visit.FindProperty("UpdateAt")!.GetDefaultValueSql());
        var version = visit.FindProperty("_rowVersion")!;
        Assert.True(version.IsConcurrencyToken);
        Assert.Equal("RowVersion", version.GetColumnName());
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, version.ValueGenerated);
        Assert.False(context.Database.HasPendingModelChanges());
        var activeIndex = Assert.Single(visit.GetIndexes(), index => index.GetDatabaseName() == "IX_Visits_ActivePerson");
        Assert.True(activeIndex.IsUnique);
        Assert.Equal("[ExitTime] IS NULL", activeIndex.GetFilter());
        Assert.Equal(nameof(VisitEntity.PersonId), Assert.Single(activeIndex.Properties).Name);
        Assert.Null(person.FindProperty(nameof(PersonEntity.FullName)));
        Assert.Null(visit.FindProperty(nameof(VisitEntity.Duration)));
        Assert.Null(visit.FindProperty(nameof(VisitEntity.isActive)));
    }
}
