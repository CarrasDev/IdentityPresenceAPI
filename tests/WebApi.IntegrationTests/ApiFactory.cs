using Data.Persistence;
using Domain;
using Domain.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WebApi.ErrorHandling;

namespace WebApi.IntegrationTests;

internal sealed class ApiFactory : WebApplicationFactory<ApiExceptionHandler>
{
    private readonly string _environment;

    public ApiFactory(string? environment = null)
    {
        _environment = environment ?? Environments.Production;
    }

    public TestPersonRepository Persons { get; } = new();
    public TestVisitRepository Visits { get; } = new();
    public TestLogProvider Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<ApplicationDbContext>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<IRepository<PersonEntity, Guid>>();
            services.RemoveAll<ICodeRepository<PersonEntity>>();
            services.RemoveAll<IRepository<VisitEntity, Guid>>();
            services.RemoveAll<IVisitRepository<VisitEntity>>();
            services.AddSingleton<IRepository<PersonEntity, Guid>>(Persons);
            services.AddSingleton<ICodeRepository<PersonEntity>>(Persons);
            services.AddSingleton<IRepository<VisitEntity, Guid>>(Visits);
            services.AddSingleton<IVisitRepository<VisitEntity>>(Visits);
        });
    }
}
