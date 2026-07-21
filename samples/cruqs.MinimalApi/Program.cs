using cruqs;
using cruqs.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCruqs();
builder.Services.AddSingleton<IFactRepository, InMemoryFactRepository>();
builder.Services.AddSingleton<IWriteLocker, InMemoryWriteLocker>();

var app = builder.Build();

app.MapGet("/", (ICommandMediator mediator, IAggregateInstanceProvider aggregates) => Results.Ok(new
{
    name = "cruqs Minimal API sample",
    mediator = mediator.GetType().FullName,
    aggregateInstanceProvider = aggregates.GetType().FullName,
    tip = "Register your IAggregate/IAggregateRoot implementations, then call ICommandMediator.Execute from your endpoints."
}));

app.Run();

file sealed class InMemoryWriteLocker : IWriteLocker
{
    private readonly HashSet<string> _locks = new();
    private readonly object _gate = new();

    public Task<bool> Lock(string aggregateId, string lockingInstanceId, TimeSpan? optionalExpiration = null)
    {
        lock (_gate) return Task.FromResult(_locks.Add(aggregateId));
    }

    public Task<bool> Lock(IEnumerable<string> aggregateIds, string lockingInstanceId, TimeSpan? optionalExpiration = null)
    {
        lock (_gate)
        {
            foreach (var id in aggregateIds)
            {
                _locks.Add(id);
            }
            return Task.FromResult(true);
        }
    }

    public Task<bool> Release(string aggregateId)
    {
        lock (_gate) return Task.FromResult(_locks.Remove(aggregateId));
    }

    public Task<bool> Release(IEnumerable<string> aggregateIds)
    {
        lock (_gate)
        {
            foreach (var id in aggregateIds)
            {
                _locks.Remove(id);
            }
            return Task.FromResult(true);
        }
    }
}

file sealed class InMemoryFactRepository : IFactRepository
{
    public Task Persist(IEnumerable<IFact> facts) => Task.CompletedTask;

    public Task<IPersistedFact> GetFactById(Guid factId) =>
        Task.FromResult<IPersistedFact>(null!);

    public Task<IQueryable<IPersistedFact>> GetAllAsync() =>
        Task.FromResult(Enumerable.Empty<IPersistedFact>().AsQueryable());

    public Task<IQueryable<IPersistedFact>> GetAllSinceTimeStampAsync(DateTimeOffset dateTimeOffset) =>
        GetAllAsync();

    public Task<IQueryable<IPersistedFact>> GetAllFactsForAggregate(Guid aggregateId) =>
        GetAllAsync();

    public Task<IDictionary<Guid, IReadOnlyCollection<IPersistedFact>>> GetFactsByAggregateRootIds(IEnumerable<Guid> aggregateIds)
    {
        IDictionary<Guid, IReadOnlyCollection<IPersistedFact>> result =
            aggregateIds.ToDictionary(
                id => id,
                _ => (IReadOnlyCollection<IPersistedFact>)Array.Empty<IPersistedFact>());
        return Task.FromResult(result);
    }
}
