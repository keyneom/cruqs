using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace cruqs
{
    /// <summary>
    /// In-process fact store for samples and tests. Thread-safe for basic Persist/query.
    /// </summary>
    public class InMemoryFactRepository : IFactRepository
    {
        private readonly object _gate = new();
        private readonly Dictionary<Guid, List<IPersistedFact>> _byRoot = new();
        private readonly Dictionary<Guid, IPersistedFact> _byFactId = new();

        /// <summary>
        /// Optional resolver for AggregateRootType when persisting. Defaults to first generic arg
        /// of the fact type, or the fact's runtime type for non-generic facts (e.g. SnapshotFact).
        /// </summary>
        public Func<IFact, string> ResolveAggregateRootType { get; set; }

        public Task Persist(IEnumerable<IFact> facts)
        {
            lock (_gate)
            {
                foreach (var fact in facts)
                {
                    if (!_byRoot.TryGetValue(fact.AggregateRootId, out var list))
                    {
                        _byRoot[fact.AggregateRootId] = list = new List<IPersistedFact>();
                    }

                    var entityType = fact.GetType().IsGenericType
                        ? fact.GetType().GetGenericArguments()[0].AssemblyQualifiedName
                        : fact.GetType().AssemblyQualifiedName;

                    var rootType = ResolveAggregateRootType?.Invoke(fact)
                        ?? (list.FirstOrDefault()?.AggregateRootType)
                        ?? entityType;

                    var persisted = new InMemoryPersistedFact
                    {
                        FactId = Guid.NewGuid(),
                        AggregateRootId = fact.AggregateRootId,
                        AggregateRootType = rootType,
                        EntityId = fact.EntityId,
                        EntityType = entityType,
                        CreatedAt = DateTimeOffset.UtcNow,
                        CreatedByUserId = Guid.Empty,
                        Fact = fact,
                    };
                    list.Add(persisted);
                    _byFactId[persisted.FactId] = persisted;
                }
            }
            return Task.CompletedTask;
        }

        /// <summary>Replace the entire stream for a root (e.g. after compaction).</summary>
        public Task ReplaceStream(Guid aggregateRootId, string aggregateRootType, IEnumerable<IFact> facts)
        {
            lock (_gate)
            {
                if (_byRoot.TryGetValue(aggregateRootId, out var old))
                {
                    foreach (var f in old) _byFactId.Remove(f.FactId);
                }
                var list = new List<IPersistedFact>();
                foreach (var fact in facts)
                {
                    var entityType = fact.GetType().IsGenericType
                        ? fact.GetType().GetGenericArguments()[0].AssemblyQualifiedName
                        : fact.GetType().AssemblyQualifiedName;
                    var persisted = new InMemoryPersistedFact
                    {
                        FactId = Guid.NewGuid(),
                        AggregateRootId = aggregateRootId,
                        AggregateRootType = aggregateRootType,
                        EntityId = fact.EntityId,
                        EntityType = entityType,
                        CreatedAt = DateTimeOffset.UtcNow,
                        CreatedByUserId = Guid.Empty,
                        Fact = fact,
                    };
                    list.Add(persisted);
                    _byFactId[persisted.FactId] = persisted;
                }
                _byRoot[aggregateRootId] = list;
            }
            return Task.CompletedTask;
        }

        public Task<IPersistedFact> GetFactById(Guid factId)
        {
            lock (_gate)
            {
                _byFactId.TryGetValue(factId, out var fact);
                return Task.FromResult(fact);
            }
        }

        public Task<IQueryable<IPersistedFact>> GetAllAsync()
        {
            lock (_gate)
            {
                return Task.FromResult(_byRoot.Values.SelectMany(x => x).ToList().AsQueryable());
            }
        }

        public Task<IQueryable<IPersistedFact>> GetAllSinceTimeStampAsync(DateTimeOffset dateTimeOffset)
        {
            lock (_gate)
            {
                return Task.FromResult(
                    _byRoot.Values.SelectMany(x => x).Where(f => f.CreatedAt >= dateTimeOffset).ToList().AsQueryable());
            }
        }

        public Task<IQueryable<IPersistedFact>> GetAllFactsForAggregate(Guid aggregateId)
        {
            lock (_gate)
            {
                var list = _byRoot.TryGetValue(aggregateId, out var facts) ? facts : new List<IPersistedFact>();
                return Task.FromResult(list.ToList().AsQueryable());
            }
        }

        public Task<IDictionary<Guid, IReadOnlyCollection<IPersistedFact>>> GetFactsByAggregateRootIds(IEnumerable<Guid> aggregateIds)
        {
            lock (_gate)
            {
                IDictionary<Guid, IReadOnlyCollection<IPersistedFact>> result = aggregateIds.ToDictionary(
                    id => id,
                    id => (IReadOnlyCollection<IPersistedFact>)new ReadOnlyCollection<IPersistedFact>(
                        _byRoot.TryGetValue(id, out var list) ? list.ToList() : new List<IPersistedFact>()));
                return Task.FromResult(result);
            }
        }
    }

    public sealed class InMemoryPersistedFact : IPersistedFact
    {
        public Guid FactId { get; set; }
        public Guid AggregateRootId { get; set; }
        public string AggregateRootType { get; set; }
        public Guid EntityId { get; set; }
        public string EntityType { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public Guid CreatedByUserId { get; set; }
        public IFact Fact { get; set; }
    }
}
