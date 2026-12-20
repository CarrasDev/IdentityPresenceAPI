using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Data.Persistence;
using Data.Repositories;
using Domain;
using Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WebApi.IntegrationTests;

public class VisitConcurrencyTests : ApiTestBase
{
    private static readonly DateTime Entry = new(2025, 1, 2, 10, 0, 0, DateTimeKind.Utc);
    private readonly ReadGate gate = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton(gate);
        services.AddScoped<VisitRepository>();
        services.AddScoped<IRepository<VisitEntity, Guid>>(sp => new CoordinatedRepository(sp.GetRequiredService<VisitRepository>(), gate));
        services.AddScoped<IVisitRepository<VisitEntity>>(sp => new CoordinatedRepository(sp.GetRequiredService<VisitRepository>(), gate));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentEntries_BothReadNoActiveVisit_OnlyOneIsSaved(bool byCode)
    {
        var personId = await CreatePersonAsync();
        gate.Start(GateMode.Entry);
        try
        {
            var first = Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = Entry });
            await gate.FirstRead;
            object secondRequest = byCode ? new { code = "ABC", entryTime = Entry.AddMinutes(1) } : new { personId, entryTime = Entry.AddMinutes(1) };
            var second = Client.PostAsJsonAsync("/api/visits/entry", secondRequest);
            await gate.SecondRead;
            gate.ReleaseFirst();
            var accepted = await first.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
            var visitId = (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            gate.ReleaseSecond();
            var rejected = await second.WaitAsync(TimeSpan.FromSeconds(20));
            await AssertErrorAsync(rejected, HttpStatusCode.Conflict);

            await using var scope = CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var visit = Assert.Single(await db.Visits.AsNoTracking().ToArrayAsync());
            Assert.Equal(visitId, visit.Id);
            Assert.Equal(personId, visit.PersonId);
            Assert.Equal(Entry, visit.EntryTime);
            Assert.Null(visit.ExitTime);
            Assert.Equal(personId, Assert.Single(await db.Persons.AsNoTracking().ToArrayAsync()).Id);
        }
        finally { gate.ReleaseAll(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Entry_PersonDeletedAfterLookup_ReturnsNotFoundWithoutSaving(bool byCode)
    {
        var personId = await CreatePersonAsync();
        gate.Start(GateMode.Entry);
        try
        {
            object request = byCode ? new { code = "ABC", entryTime = Entry } : new { personId, entryTime = Entry };
            var entry = Client.PostAsJsonAsync("/api/visits/entry", request);
            await gate.FirstRead;
            await using (var scope = CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                Assert.Equal(1, await db.Persons.Where(p => p.Id == personId).ExecuteDeleteAsync());
            }
            gate.ReleaseFirst();
            await AssertErrorAsync(await entry.WaitAsync(TimeSpan.FromSeconds(20)), HttpStatusCode.NotFound);
            await using var verify = CreateScope();
            var persisted = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Empty(await persisted.Persons.AsNoTracking().ToArrayAsync());
            Assert.Empty(await persisted.Visits.AsNoTracking().ToArrayAsync());
        }
        finally { gate.ReleaseAll(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentExits_BothReadActiveVisit_FirstExitIsPreserved(bool byCode)
    {
        var personId = await CreatePersonAsync();
        var create = await Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = Entry });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var visitId = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        gate.Start(byCode ? GateMode.ExitByCode : GateMode.ExitById);
        try
        {
            object firstRequest = byCode ? new { code = "ABC", exitTime = Entry.AddHours(1) } : new { visitId, exitTime = Entry.AddHours(1) };
            object secondRequest = byCode ? new { code = "ABC", exitTime = Entry.AddHours(2) } : new { visitId, exitTime = Entry.AddHours(2) };
            var first = Client.PostAsJsonAsync("/api/visits/exit", firstRequest);
            await gate.FirstRead;
            var second = Client.PostAsJsonAsync("/api/visits/exit", secondRequest);
            await gate.SecondRead;
            gate.ReleaseFirst();
            var accepted = await first.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
            var body = await accepted.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(visitId, body.GetProperty("id").GetGuid());
            Assert.Equal(Entry.AddHours(1), body.GetProperty("exitTime").GetDateTime());
            Assert.False(body.TryGetProperty("rowVersion", out _));
            gate.ReleaseSecond();
            await AssertErrorAsync(await second.WaitAsync(TimeSpan.FromSeconds(20)), HttpStatusCode.Conflict);
            gate.Stop();
            await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/exit", new { code = "ABC", exitTime = Entry.AddHours(3) }), HttpStatusCode.NotFound);

            await using var scope = CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var visit = Assert.Single(await db.Visits.AsNoTracking().ToArrayAsync());
            Assert.Equal(visitId, visit.Id);
            Assert.Equal(personId, visit.PersonId);
            Assert.Equal(Entry, visit.EntryTime);
            Assert.Equal(Entry.AddHours(1), visit.ExitTime);
        }
        finally { gate.ReleaseAll(); }
    }

    [Fact]
    public async Task Exit_VisitDeletedAfterRead_ReturnsNotFound()
    {
        var personId = await CreatePersonAsync();
        var create = await Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = Entry });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var visitId = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        gate.Start(GateMode.ExitById);
        try
        {
            var exit = Client.PostAsJsonAsync("/api/visits/exit", new { visitId, exitTime = Entry.AddHours(1) });
            await gate.FirstRead;
            await using (var scope = CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                Assert.Equal(1, await db.Visits.Where(v => v.Id == visitId).ExecuteDeleteAsync());
            }
            gate.ReleaseFirst();
            await AssertErrorAsync(await exit.WaitAsync(TimeSpan.FromSeconds(20)), HttpStatusCode.NotFound);
            await using var verify = CreateScope();
            var persisted = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Empty(await persisted.Visits.ToArrayAsync());
            Assert.Equal(personId, Assert.Single(await persisted.Persons.ToArrayAsync()).Id);
        }
        finally { gate.ReleaseAll(); }
    }

    [Fact]
    public async Task Entry_OtherUniqueIndexViolation_IsNotReportedAsActiveVisitConflict()
    {
        var personId = await CreatePersonAsync();
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var other = new PersonEntity("OTHER", "Ana", "Garcia", "ana@example.com", "1234567");
            db.Persons.Add(other);
            db.Visits.Add(new VisitEntity(other.Id, Entry));
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IX_Test_VisitEntryTime ON dbo.Visits (EntryTime)");
        }

        var response = await Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = Entry });
        await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("IX_Test_VisitEntryTime", body);
        Assert.DoesNotContain("2601", body);
        await using var verify = CreateScope();
        var dbAfter = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var visit = Assert.Single(await dbAfter.Visits.AsNoTracking().ToArrayAsync());
        Assert.NotEqual(personId, visit.PersonId);
        Assert.Equal(Entry, visit.EntryTime);
        Assert.Null(visit.ExitTime);
    }

    private async Task<Guid> CreatePersonAsync()
    {
        var response = await Client.PostAsJsonAsync("/api/persons", new { code = "ABC", firstName = "Ana", lastName = "Garcia", email = "ana@example.com", phoneNumber = "1234567" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status) => AssertProblemAsync(response, status);

    private enum GateMode { None, Entry, ExitById, ExitByCode }

    private sealed class ReadGate
    {
        private readonly TaskCompletionSource firstRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource secondRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource releaseFirst = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource releaseSecond = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int reads;
        private GateMode mode;
        public Task FirstRead => firstRead.Task.WaitAsync(TimeSpan.FromSeconds(20));
        public Task SecondRead => secondRead.Task.WaitAsync(TimeSpan.FromSeconds(20));
        public void Start(GateMode value) => mode = value;
        public bool IsActive(GateMode value) => mode == value;
        public void Stop() => mode = GateMode.None;
        public void ReleaseFirst() => releaseFirst.TrySetResult();
        public void ReleaseSecond() => releaseSecond.TrySetResult();
        public void ReleaseAll() { ReleaseFirst(); ReleaseSecond(); }
        public async Task WaitAsync(GateMode value)
        {
            if (mode != value) return;
            var count = Interlocked.Increment(ref reads);
            if (count == 1) { firstRead.TrySetResult(); await releaseFirst.Task.WaitAsync(TimeSpan.FromSeconds(20)); }
            else if (count == 2) { secondRead.TrySetResult(); await releaseSecond.Task.WaitAsync(TimeSpan.FromSeconds(20)); }
            else throw new InvalidOperationException("Unexpected coordinated read.");
        }
    }

    private sealed class CoordinatedRepository(VisitRepository inner, ReadGate gate) : IRepository<VisitEntity, Guid>, IVisitRepository<VisitEntity>
    {
        public async Task<VisitEntity?> GetByIdAsync(Guid id)
        {
            var result = await inner.GetByIdAsync(id);
            if (gate.IsActive(GateMode.ExitById) && (result is null || !result.isActive))
                throw new InvalidOperationException("The coordinated exit must observe an active visit.");
            await gate.WaitAsync(GateMode.ExitById);
            return result;
        }
        public Task<IEnumerable<VisitEntity>> GetAllAsync() => inner.GetAllAsync();
        public Task AddAsync(VisitEntity entity) => inner.AddAsync(entity);
        public Task UpdateAsync(VisitEntity entity) => inner.UpdateAsync(entity);
        public Task DeleteAsync(VisitEntity entity) => inner.DeleteAsync(entity);
        public Task<int> SaveChangesAsync() => inner.SaveChangesAsync();
        public async Task<bool> HasActiveVisitAsync(Guid personId)
        {
            var result = await inner.HasActiveVisitAsync(personId);
            if (gate.IsActive(GateMode.Entry) && result)
                throw new InvalidOperationException("The coordinated entry must observe no active visit.");
            await gate.WaitAsync(GateMode.Entry);
            return result;
        }
        public async Task<VisitEntity?> GetActiveVisitByPersonCodeAsync(string personCode)
        {
            var result = await inner.GetActiveVisitByPersonCodeAsync(personCode);
            if (gate.IsActive(GateMode.ExitByCode) && (result is null || !result.isActive))
                throw new InvalidOperationException("The coordinated exit must observe an active visit.");
            await gate.WaitAsync(GateMode.ExitByCode);
            return result;
        }
        public Task<IEnumerable<VisitEntity>> GetActiveVisitsAsync() => inner.GetActiveVisitsAsync();
        public Task<IEnumerable<VisitEntity>> GetVisitsByPersonIdAsync(Guid personId) => inner.GetVisitsByPersonIdAsync(personId);
    }
}
