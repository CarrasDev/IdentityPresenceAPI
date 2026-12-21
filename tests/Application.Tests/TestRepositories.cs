using Domain;
using Domain.Abstractions;

namespace Application.Tests;

internal sealed class TestRepository<TEntity> : IRepository<TEntity, Guid> where TEntity : class
{
    public TEntity? Entity { get; set; }
    public Exception? ReadException { get; set; }
    public Exception? SaveException { get; set; }
    public int Adds { get; private set; }
    public int Updates { get; private set; }
    public int Deletes { get; private set; }
    public int Saves { get; private set; }

    public Task<TEntity?> GetByIdAsync(Guid id)
    {
        if (ReadException != null) throw ReadException;
        return Task.FromResult(Entity);
    }

    public Task<IEnumerable<TEntity>> GetAllAsync() => throw new NotSupportedException();
    public Task AddAsync(TEntity entity) { Adds++; return Task.CompletedTask; }
    public Task UpdateAsync(TEntity entity) { Updates++; return Task.CompletedTask; }
    public Task DeleteAsync(TEntity entity) { Deletes++; return Task.CompletedTask; }
    public Task<int> SaveChangesAsync()
    {
        Saves++;
        if (SaveException != null) throw SaveException;
        return Task.FromResult(1);
    }
}

internal sealed class TestPersonCodeRepository : ICodeRepository<PersonEntity>
{
    public PersonEntity? Person { get; set; }
    public bool Exists { get; set; }
    public Exception? Error { get; set; }

    public Task<PersonEntity?> GetByCodeAsync(string code)
    {
        if (Error != null) throw Error;
        return Task.FromResult(Person);
    }

    public Task<bool> ExistsWithCodeAsync(string code)
    {
        if (Error != null) throw Error;
        return Task.FromResult(Exists);
    }
}

internal sealed class TestVisitRepository : IVisitRepository<VisitEntity>
{
    public bool HasActiveVisit { get; set; }
    public VisitEntity? ActiveVisit { get; set; }
    public Exception? Error { get; set; }

    public Task<bool> HasActiveVisitAsync(Guid personId)
    {
        if (Error != null) throw Error;
        return Task.FromResult(HasActiveVisit);
    }

    public Task<VisitEntity?> GetActiveVisitByPersonCodeAsync(string personCode)
    {
        if (Error != null) throw Error;
        return Task.FromResult(ActiveVisit);
    }

    public Task<IEnumerable<VisitEntity>> GetActiveVisitsAsync() => throw new NotSupportedException();
    public Task<IEnumerable<VisitEntity>> GetVisitsByPersonIdAsync(Guid personId) => throw new NotSupportedException();
}
