using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using Xunit;

namespace cruqs.test
{
    public class CompactionEdgeCaseTests
    {
        readonly Mock<IDependencyContainer> _mockContainer = new();
        readonly Mock<IWriteLocker> _mockWriteLocker = new();
        readonly InMemoryPersistingFactRepository _repo = new();
        AggregateInstanceProvider _provider;
        TRootAggregate _root;
        TNestedAggregate _nested;
        CommandMediator _mediator;

        public CompactionEdgeCaseTests()
        {
            Reset();
            _mockWriteLocker.Setup(wl => wl.Lock(It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan?>())).ReturnsAsync(true);
            _mockWriteLocker.Setup(wl => wl.Release(It.IsAny<IEnumerable<string>>())).ReturnsAsync(true);
        }

        void Reset()
        {
            _provider = new AggregateInstanceProvider(_mockContainer.Object, _repo, _mockWriteLocker.Object);
            _root = new TRootAggregate(_provider);
            _nested = new TNestedAggregate(_provider);
            _mediator = new CommandMediator(_provider, _repo);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregateRoot<TFlatModel>))).Returns(() => _root);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TFlatModel>))).Returns(() => _root);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TNestedFlatModel>))).Returns(() => { _nested = new TNestedAggregate(_provider); return _nested; });
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TDoubleNestedFlatModel>))).Returns(() => new TDoubleNestedAggregate(_provider));
        }

        [Fact]
        public async Task Snapshot_RootOnly_Replays()
        {
            var rootId = Guid.NewGuid();
            await _mediator.Execute(new ICommand[]
            {
                new Create<TFlatModel>
                {
                    CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = rootId,
                    Entity = new Dictionary<string, string>
                    {
                        { nameof(TFlatModel.Id), rootId.ToString() },
                        { nameof(TFlatModel.Data), "Solo" },
                        { nameof(TFlatModel.Deleted), "false" },
                    }
                }
            });
            var snapshot = FactCompactor.CreateSnapshot(_root, typeof(TFlatModel), _root.PersistedFacts.Count);
            snapshot.Entities.Should().ContainSingle();
            var compacted = FactCompactor.Compact(_root.PersistedFacts, snapshot);
            Reset();
            await _root.ApplyFacts(compacted, toPersistedState: true);
            _root.InMemoryState.Data.Should().Be("Solo");
        }

        [Fact]
        public async Task Snapshot_IncludesSoftDeletedNested()
        {
            var rootId = Guid.NewGuid();
            var nestedId = Guid.NewGuid();
            await _mediator.Execute(new ICommand[]
            {
                new Create<TFlatModel>
                {
                    CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = rootId,
                    Entity = new Dictionary<string, string>
                    {
                        { nameof(TFlatModel.Id), rootId.ToString() },
                        { nameof(TFlatModel.Data), "R" },
                        { nameof(TFlatModel.Deleted), "false" },
                    }
                },
                new Create<TNestedFlatModel>
                {
                    CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = nestedId,
                    Entity = new Dictionary<string, string>
                    {
                        { nameof(TNestedFlatModel.Id), nestedId.ToString() },
                        { nameof(TNestedFlatModel.ParentId), rootId.ToString() },
                        { nameof(TNestedFlatModel.Deleted), "false" },
                    }
                },
                new Delete<TNestedFlatModel> { CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = nestedId }
            });
            _nested.InMemoryState.Deleted.Should().BeTrue();
            var snapshot = FactCompactor.CreateSnapshot(_root, typeof(TFlatModel), _root.PersistedFacts.Count);
            snapshot.Entities.Should().Contain(e => e.EntityId == nestedId);
            var compacted = FactCompactor.Compact(_root.PersistedFacts, snapshot);
            Reset();
            await _root.ApplyFacts(compacted, toPersistedState: true);
            _nested.InMemoryState.Deleted.Should().BeTrue();
        }

        [Fact]
        public async Task DoubleCompaction_KeepsLatestState()
        {
            var rootId = Guid.NewGuid();
            await _mediator.Execute(new ICommand[]
            {
                new Create<TFlatModel>
                {
                    CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = rootId,
                    Entity = new Dictionary<string, string>
                    {
                        { nameof(TFlatModel.Id), rootId.ToString() },
                        { nameof(TFlatModel.Data), "A" },
                        { nameof(TFlatModel.Deleted), "false" },
                    }
                },
                new Update<TFlatModel>
                {
                    CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = rootId,
                    Updates = new Dictionary<string, string> { { nameof(TFlatModel.Data), "B" } }
                }
            });
            _root.PersistedFacts = FactCompactor.SnapshotAndCompact(_root, typeof(TFlatModel), _root.PersistedFacts).ToList();
            await _mediator.Execute(new ICommand[]
            {
                new Update<TFlatModel>
                {
                    CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = rootId,
                    Updates = new Dictionary<string, string> { { nameof(TFlatModel.Data), "C" } }
                }
            });
            var second = FactCompactor.SnapshotAndCompact(_root, typeof(TFlatModel), _root.PersistedFacts);
            Reset();
            await _root.ApplyFacts(second, toPersistedState: true);
            _root.InMemoryState.Data.Should().Be("C");
            second.OfType<SnapshotFact>().Should().ContainSingle();
        }

        [Fact]
        public void Compact_ZeroCount_PrependsSnapshot()
        {
            var facts = new List<IFact>
            {
                new Created<TFlatModel>(Guid.NewGuid(), new Dictionary<string, string> { { "Id", Guid.NewGuid().ToString() } })
            };
            var snapshot = new SnapshotFact(Guid.NewGuid(), typeof(TFlatModel).AssemblyQualifiedName, 0, Array.Empty<EntitySnapshot>());
            var compacted = FactCompactor.Compact(facts, snapshot);
            compacted.Should().HaveCount(2);
            compacted[0].Should().BeSameAs(snapshot);
        }
    }
}
