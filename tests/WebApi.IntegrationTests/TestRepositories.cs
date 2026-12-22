using Domain;
using Domain.Abstractions;

namespace WebApi.IntegrationTests;

internal sealed class TestPersonRepository : IRepository<PersonEntity, Guid>, ICodeRepository<PersonEntity>
{
    public PersonEntity? Person { get; set; }
    public Exception? ReadException { get; set; }
    public int Reads { get; private set; }
    public int Updates { get; private set; }
    public int Saves { get; private set; }

    public Task<PersonEntity?> GetByIdAsync(Guid id)
    {
        Reads++;
        if (ReadException is not null)
            throw ReadException;

        return Task.FromResult(Person?.Id == id ? Person : null);
    }

    public Task<IEnumerable<PersonEntity>> GetAllAsync() => throw new NotSupportedException();
    public Task<PersonEntity?> GetByCodeAsync(string code) => throw new NotSupportedException();
    public Task<bool> ExistsWithCodeAsync(string code) => throw new NotSupportedException();
    public Task AddAsync(PersonEntity entity) => throw new NotSupportedException();
    public Task UpdateAsync(PersonEntity entity) { Updates++; throw new NotSupportedException(); }
    public Task DeleteAsync(PersonEntity entity) => throw new NotSupportedException();
    public Task<int> SaveChangesAsync() { Saves++; throw new NotSupportedException(); }
}

internal sealed class TestVisitRepository : IRepository<VisitEntity, Guid>, IVisitRepository<VisitEntity>
{
    public Task<VisitEntity?> GetByIdAsync(Guid id) => throw new NotSupportedException();
    public Task<IEnumerable<VisitEntity>> GetAllAsync() => throw new NotSupportedException();
    public Task AddAsync(VisitEntity entity) => throw new NotSupportedException();
    public Task UpdateAsync(VisitEntity entity) => throw new NotSupportedException();
    public Task DeleteAsync(VisitEntity entity) => throw new NotSupportedException();
    public Task<int> SaveChangesAsync() => throw new NotSupportedException();
    public Task<bool> HasActiveVisitAsync(Guid personId) => throw new NotSupportedException();
    public Task<VisitEntity?> GetActiveVisitByPersonCodeAsync(string personCode) => throw new NotSupportedException();
    public Task<IEnumerable<VisitEntity>> GetActiveVisitsAsync() => throw new NotSupportedException();
    public Task<IEnumerable<VisitEntity>> GetVisitsByPersonIdAsync(Guid personId) => throw new NotSupportedException();
}
