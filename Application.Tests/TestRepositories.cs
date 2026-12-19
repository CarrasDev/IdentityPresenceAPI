using Domain;
using Domain.Abstractions;

namespace Application.Tests;

internal sealed class TestRepository<T> : IRepository<T, Guid> where T : class
{
    public Func<Guid, T?> Find { get; set; } = _ => null;
    public IEnumerable<T> All { get; set; } = Array.Empty<T>();
    public List<string> Calls { get; } = new();
    public List<T> Added { get; } = new();
    public List<T> Updated { get; } = new();
    public List<T> Deleted { get; } = new();
    public List<Guid> RequestedIds { get; } = new();
    public string? FailOn { get; set; }
    public Exception Failure { get; } = new InvalidOperationException("repository failure");

    private void Record(string operation)
    {
        Calls.Add(operation);
        if (FailOn == operation) throw Failure;
    }

    public Task<T?> GetByIdAsync(Guid id)
    {
        Record("GetById");
        RequestedIds.Add(id);
        return Task.FromResult(Find(id));
    }

    public Task<IEnumerable<T>> GetAllAsync()
    {
        Record("GetAll");
        return Task.FromResult(All);
    }

    public Task AddAsync(T entity)
    {
        Record("Add");
        Added.Add(entity);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(T entity)
    {
        Record("Update");
        Updated.Add(entity);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(T entity)
    {
        Record("Delete");
        Deleted.Add(entity);
        return Task.CompletedTask;
    }

    public Task<int> SaveChangesAsync()
    {
        Record("Save");
        return Task.FromResult(1);
    }
}

internal sealed class TestCodeRepository : ICodeRepository<PersonEntity>
{
    public PersonEntity? Person { get; set; }
    public bool Exists { get; set; }
    public List<string> LookedUpCodes { get; } = new();
    public List<string> CheckedCodes { get; } = new();
    public Exception? Failure { get; set; }

    public Task<PersonEntity?> GetByCodeAsync(string code)
    {
        LookedUpCodes.Add(code);
        if (Failure != null) throw Failure;
        return Task.FromResult(Person);
    }

    public Task<bool> ExistsWithCodeAsync(string code)
    {
        CheckedCodes.Add(code);
        if (Failure != null) throw Failure;
        return Task.FromResult(Exists);
    }
}

internal sealed class TestVisitRepository : IVisitRepository<VisitEntity>
{
    public bool HasActiveVisit { get; set; }
    public VisitEntity? ActiveVisit { get; set; }
    public IEnumerable<VisitEntity> ActiveVisits { get; set; } = Array.Empty<VisitEntity>();
    public IEnumerable<VisitEntity> PersonVisits { get; set; } = Array.Empty<VisitEntity>();
    public List<Guid> CheckedPersonIds { get; } = new();
    public List<Guid> RequestedPersonIds { get; } = new();
    public List<string> RequestedCodes { get; } = new();
    public int ActiveQueries { get; private set; }
    public Exception? Failure { get; set; }

    public Task<bool> HasActiveVisitAsync(Guid personId)
    {
        CheckedPersonIds.Add(personId);
        if (Failure != null) throw Failure;
        return Task.FromResult(HasActiveVisit);
    }

    public Task<VisitEntity?> GetActiveVisitByPersonCodeAsync(string personCode)
    {
        RequestedCodes.Add(personCode);
        if (Failure != null) throw Failure;
        return Task.FromResult(ActiveVisit);
    }

    public Task<IEnumerable<VisitEntity>> GetActiveVisitsAsync()
    {
        ActiveQueries++;
        if (Failure != null) throw Failure;
        return Task.FromResult(ActiveVisits);
    }

    public Task<IEnumerable<VisitEntity>> GetVisitsByPersonIdAsync(Guid personId)
    {
        RequestedPersonIds.Add(personId);
        if (Failure != null) throw Failure;
        return Task.FromResult(PersonVisits);
    }
}

internal static class Fixtures
{
    public static PersonEntity Person() => new("abc", "Ana", "Garcia", "ana@example.com", "1234567");
    public static DateTime Entry => new(2020, 1, 1, 9, 0, 0, DateTimeKind.Utc);
    public static VisitEntity Visit() => new(Guid.NewGuid(), Entry);
}
