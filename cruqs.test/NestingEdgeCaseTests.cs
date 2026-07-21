using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using Xunit;

namespace cruqs.test
{
    public class NestingEdgeCaseTests
    {
        readonly Mock<IDependencyContainer> _mockContainer = new();
        readonly Mock<IWriteLocker> _mockWriteLocker = new();
        readonly InMemoryPersistingFactRepository _factRepository = new();
        AggregateInstanceProvider _aggregateInstanceProvider;
        TRootAggregate _rootAggregate;
        TNestedAggregate _nestedAggregate;
        TDoubleNestedAggregate _doubleNestedAggregate;
        CommandMediator _commandMediator;

        Guid _rootId;
        Guid _nestedId;
        Guid _doubleNestedId;

        public NestingEdgeCaseTests()
        {
            ResetAggregates();
            SetupWriteLocker();
        }

        void ResetAggregates()
        {
            _aggregateInstanceProvider = new AggregateInstanceProvider(_mockContainer.Object, _factRepository, _mockWriteLocker.Object);
            _rootAggregate = new TRootAggregate(_aggregateInstanceProvider);
            _nestedAggregate = new TNestedAggregate(_aggregateInstanceProvider);
            _doubleNestedAggregate = new TDoubleNestedAggregate(_aggregateInstanceProvider);
            _commandMediator = new CommandMediator(_aggregateInstanceProvider, _factRepository);

            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregateRoot<TFlatModel>))).Returns(() => _rootAggregate);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TFlatModel>))).Returns(() => _rootAggregate);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TNestedFlatModel>))).Returns(() =>
            {
                _nestedAggregate = new TNestedAggregate(_aggregateInstanceProvider);
                return _nestedAggregate;
            });
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TDoubleNestedFlatModel>))).Returns(() =>
            {
                _doubleNestedAggregate = new TDoubleNestedAggregate(_aggregateInstanceProvider);
                return _doubleNestedAggregate;
            });
        }

        void SetupWriteLocker()
        {
            _mockWriteLocker
                .Setup(wl => wl.Lock(It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan?>()))
                .ReturnsAsync(true);
            _mockWriteLocker
                .Setup(wl => wl.Release(It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync(true);
        }

        Create<TFlatModel> CreateRoot(Guid id) => new()
        {
            CommandId = Guid.NewGuid(),
            AggregateRootId = id,
            EntityId = id,
            Entity = new Dictionary<string, string>
            {
                { nameof(TFlatModel.Id), id.ToString() },
                { nameof(TFlatModel.Data), "Initial Value" },
                { nameof(TFlatModel.Deleted), "false" },
            }
        };

        Create<TNestedFlatModel> CreateNested(Guid rootId, Guid nestedId) => new()
        {
            CommandId = Guid.NewGuid(),
            AggregateRootId = rootId,
            EntityId = nestedId,
            Entity = new Dictionary<string, string>
            {
                { nameof(TNestedFlatModel.Id), nestedId.ToString() },
                { nameof(TNestedFlatModel.ParentId), rootId.ToString() },
                { nameof(TNestedFlatModel.Deleted), "false" },
            }
        };

        Create<TDoubleNestedFlatModel> CreateDouble(Guid rootId, Guid nestedId, Guid doubleId, string value = "Valid") => new()
        {
            CommandId = Guid.NewGuid(),
            AggregateRootId = rootId,
            EntityId = doubleId,
            Entity = new Dictionary<string, string>
            {
                { nameof(TDoubleNestedFlatModel.Id), doubleId.ToString() },
                { nameof(TDoubleNestedFlatModel.ParentId), nestedId.ToString() },
                { nameof(TDoubleNestedFlatModel.DoubleNestedValue), value },
                { nameof(TDoubleNestedFlatModel.Deleted), "false" },
            }
        };

        async Task SeedGraphAsync()
        {
            _rootId = Guid.NewGuid();
            _nestedId = Guid.NewGuid();
            _doubleNestedId = Guid.NewGuid();
            var results = await _commandMediator.Execute(new ICommand[]
            {
                CreateRoot(_rootId),
                CreateNested(_rootId, _nestedId),
                CreateDouble(_rootId, _nestedId, _doubleNestedId),
            });
            results.Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);
        }

        [Fact]
        public async Task DeleteRoot_CascadesDeletedFactsToNestedAndDoubleNested()
        {
            await SeedGraphAsync();

            var delete = new Delete<TFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _rootId,
                EntityId = _rootId,
            };

            // New provider session so we load from persisted facts
            ResetAggregates();
            var results = await _commandMediator.Execute(new ICommand[] { delete });
            results[delete.CommandId].Status.Should().Be(ResultStatus.Success);

            var deleted = results[delete.CommandId].FactsGenerated.OfType<IFact>()
                .Where(f => f.GetType().GetGenericTypeDefinition() == typeof(Deleted<>))
                .Select(f => f.EntityId)
                .ToList();

            deleted.Should().Contain(new[] { _doubleNestedId, _nestedId, _rootId });
            _rootAggregate.InMemoryState.Deleted.Should().BeTrue();
        }

        [Fact]
        public async Task DeleteNested_CascadesToDoubleNested_ButNotRoot()
        {
            await SeedGraphAsync();
            ResetAggregates();

            var deleteNested = new Delete<TNestedFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _rootId,
                EntityId = _nestedId,
            };

            var results = await _commandMediator.Execute(new ICommand[] { deleteNested });
            results[deleteNested.CommandId].Status.Should().Be(ResultStatus.Success);

            var deletedIds = results[deleteNested.CommandId].FactsGenerated.Select(f => f.EntityId).ToList();
            deletedIds.Should().Contain(new[] { _doubleNestedId, _nestedId });
            deletedIds.Should().NotContain(_rootId);
        }

        [Fact]
        public async Task InvalidParentId_FailsWithFkViolation()
        {
            _rootId = Guid.NewGuid();
            _nestedId = Guid.NewGuid();
            var badParent = Guid.NewGuid();

            var createNested = CreateNested(_rootId, _nestedId);
            createNested.Entity[nameof(TNestedFlatModel.ParentId)] = badParent.ToString();

            var results = await _commandMediator.Execute(new ICommand[]
            {
                CreateRoot(_rootId),
                createNested,
            });

            results[createNested.CommandId].Status.Should().Be(ResultStatus.Failure);
            results[createNested.CommandId].Errors.Should().Contain(e => e.Contains("FK violation"));
        }

        [Fact]
        public async Task DoubleNestedWithWrongParentId_FailsWithFkViolation()
        {
            _rootId = Guid.NewGuid();
            _nestedId = Guid.NewGuid();
            _doubleNestedId = Guid.NewGuid();

            var createDouble = CreateDouble(_rootId, _nestedId, _doubleNestedId);
            createDouble.Entity[nameof(TDoubleNestedFlatModel.ParentId)] = _rootId.ToString(); // should be nested

            var results = await _commandMediator.Execute(new ICommand[]
            {
                CreateRoot(_rootId),
                CreateNested(_rootId, _nestedId),
                createDouble,
            });

            results[createDouble.CommandId].Status.Should().Be(ResultStatus.Failure);
            results[createDouble.CommandId].Errors.Should().Contain(e => e.Contains("FK violation"));
        }

        [Fact]
        public async Task ColdLoadDoubleNestedCommand_ResolvesRootFromPersistedFactType()
        {
            await SeedGraphAsync();
            ResetAggregates();

            var update = new Update<TDoubleNestedFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _rootId,
                EntityId = _doubleNestedId,
                Updates = new Dictionary<string, string>
                {
                    { nameof(TDoubleNestedFlatModel.DoubleNestedValue), "StillValid" },
                }
            };

            var results = await _commandMediator.Execute(new ICommand[] { update });
            results[update.CommandId].Status.Should().Be(ResultStatus.Success);
            _doubleNestedAggregate.InMemoryState.DoubleNestedValue.Should().Be("StillValid");
        }

        [Fact]
        public async Task NestedAggregatesDoNotLeakAcrossExecuteCalls()
        {
            await SeedGraphAsync();
            var firstNestedRef = _nestedAggregate;

            ResetAggregates();
            // Second execute on same provider instance from SeedGraph's unlock already cleared;
            // use a fresh create on a new root to ensure new nested instance
            var root2 = Guid.NewGuid();
            var nested2 = Guid.NewGuid();
            await _commandMediator.Execute(new ICommand[]
            {
                CreateRoot(root2),
                CreateNested(root2, nested2),
            });

            _nestedAggregate.Should().NotBeSameAs(firstNestedRef);
        }
    }

    /// <summary>
    /// Stores facts with AggregateRootType so cold-load root resolution works.
    /// </summary>
    public class InMemoryPersistingFactRepository : IFactRepository
    {
        readonly Dictionary<Guid, List<IPersistedFact>> _byRoot = new();

        public Task Persist(IEnumerable<IFact> facts)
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

                list.Add(new MemoryPersistedFact
                {
                    FactId = Guid.NewGuid(),
                    AggregateRootId = fact.AggregateRootId,
                    AggregateRootType = typeof(TFlatModel).AssemblyQualifiedName,
                    EntityId = fact.EntityId,
                    EntityType = entityType,
                    CreatedAt = DateTimeOffset.UtcNow,
                    CreatedByUserId = Guid.Empty,
                    Fact = fact,
                });
            }
            return Task.CompletedTask;
        }

        public Task<IPersistedFact> GetFactById(Guid factId) =>
            Task.FromResult(_byRoot.Values.SelectMany(x => x).FirstOrDefault(f => f.FactId == factId));

        public Task<IQueryable<IPersistedFact>> GetAllAsync() =>
            Task.FromResult(_byRoot.Values.SelectMany(x => x).AsQueryable());

        public Task<IQueryable<IPersistedFact>> GetAllSinceTimeStampAsync(DateTimeOffset dateTimeOffset) =>
            Task.FromResult(_byRoot.Values.SelectMany(x => x).Where(f => f.CreatedAt >= dateTimeOffset).AsQueryable());

        public Task<IQueryable<IPersistedFact>> GetAllFactsForAggregate(Guid aggregateId) =>
            Task.FromResult((_byRoot.TryGetValue(aggregateId, out var list) ? list : Enumerable.Empty<IPersistedFact>()).AsQueryable());

        public Task<IDictionary<Guid, IReadOnlyCollection<IPersistedFact>>> GetFactsByAggregateRootIds(IEnumerable<Guid> aggregateIds)
        {
            IDictionary<Guid, IReadOnlyCollection<IPersistedFact>> result = aggregateIds.ToDictionary(
                id => id,
                id => (IReadOnlyCollection<IPersistedFact>)new ReadOnlyCollection<IPersistedFact>(
                    _byRoot.TryGetValue(id, out var list) ? list.ToList() : new List<IPersistedFact>()));
            return Task.FromResult(result);
        }

        class MemoryPersistedFact : IPersistedFact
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
}
