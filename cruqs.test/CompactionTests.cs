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
    public class CompactionTests
    {
        readonly Mock<IDependencyContainer> _mockContainer = new();
        readonly Mock<IWriteLocker> _mockWriteLocker = new();
        readonly InMemoryPersistingFactRepository _factRepository = new();
        AggregateInstanceProvider _provider;
        TRootAggregate _root;
        TNestedAggregate _nested;
        TDoubleNestedAggregate _double;
        CommandMediator _mediator;

        public CompactionTests()
        {
            Reset();
            _mockWriteLocker.Setup(wl => wl.Lock(It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan?>())).ReturnsAsync(true);
            _mockWriteLocker.Setup(wl => wl.Release(It.IsAny<IEnumerable<string>>())).ReturnsAsync(true);
        }

        void Reset()
        {
            _provider = new AggregateInstanceProvider(_mockContainer.Object, _factRepository, _mockWriteLocker.Object);
            _root = new TRootAggregate(_provider);
            _nested = new TNestedAggregate(_provider);
            _double = new TDoubleNestedAggregate(_provider);
            _mediator = new CommandMediator(_provider, _factRepository);

            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregateRoot<TFlatModel>))).Returns(() => _root);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TFlatModel>))).Returns(() => _root);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TNestedFlatModel>))).Returns(() =>
            {
                _nested = new TNestedAggregate(_provider);
                return _nested;
            });
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TDoubleNestedFlatModel>))).Returns(() =>
            {
                _double = new TDoubleNestedAggregate(_provider);
                return _double;
            });
        }

        [Fact]
        public async Task SnapshotAndCompact_ReplacesPrefix_ReplayMatchesState()
        {
            var rootId = Guid.NewGuid();
            var nestedId = Guid.NewGuid();
            var doubleId = Guid.NewGuid();

            var results = await _mediator.Execute(new ICommand[]
            {
                new Create<TFlatModel>
                {
                    CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = rootId,
                    Entity = new Dictionary<string, string>
                    {
                        { nameof(TFlatModel.Id), rootId.ToString() },
                        { nameof(TFlatModel.Data), "Initial Value" },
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
                new Create<TDoubleNestedFlatModel>
                {
                    CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = doubleId,
                    Entity = new Dictionary<string, string>
                    {
                        { nameof(TDoubleNestedFlatModel.Id), doubleId.ToString() },
                        { nameof(TDoubleNestedFlatModel.ParentId), nestedId.ToString() },
                        { nameof(TDoubleNestedFlatModel.DoubleNestedValue), "Valid" },
                        { nameof(TDoubleNestedFlatModel.Deleted), "false" },
                    }
                },
                new Update<TFlatModel>
                {
                    CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = rootId,
                    Updates = new Dictionary<string, string> { { nameof(TFlatModel.Data), "AfterUpdate" } }
                },
            });
            results.Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);

            var allFacts = _root.PersistedFacts.ToList();
            allFacts.Count.Should().BeGreaterThan(1);

            var snapshot = FactCompactor.CreateSnapshot(_root, typeof(TFlatModel), allFacts.Count);
            snapshot.Entities.Should().HaveCount(3);
            snapshot.Entities.Select(e => e.EntityId).Should().Contain(new[] { rootId, nestedId, doubleId });

            var compacted = FactCompactor.Compact(allFacts, snapshot);
            compacted.Should().HaveCount(1);
            compacted[0].Should().BeOfType<SnapshotFact>();

            // Replay compacted stream on a fresh root
            Reset();
            await _root.ApplyFacts(compacted, toPersistedState: true);
            _root.InMemoryState.Data.Should().Be("AfterUpdate");
            _root.HasOneNestedAggregates.Should().ContainKey(typeof(TNestedFlatModel));
            _nested.HasManyNestedAggregates[typeof(TDoubleNestedFlatModel)].Should().ContainKey(doubleId);
            _double.InMemoryState.DoubleNestedValue.Should().Be("Valid");
        }

        [Fact]
        public async Task Compact_KeepsTailFacts_AfterSnapshot()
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
                        { nameof(TFlatModel.Data), "Initial Value" },
                        { nameof(TFlatModel.Deleted), "false" },
                    }
                },
            });

            var factsBefore = _root.PersistedFacts.ToList();
            var snapshot = FactCompactor.CreateSnapshot(_root, typeof(TFlatModel), factsBefore.Count);

            // Simulate a new fact after snapshot point
            var tailUpdate = new Updated<TFlatModel>(rootId, rootId, new Dictionary<string, string>
            {
                { nameof(TFlatModel.Data), "TailValue" }
            });
            var stream = factsBefore.Concat(new IFact[] { tailUpdate }).ToList();

            var compacted = FactCompactor.Compact(stream, snapshot);
            compacted.Should().HaveCount(2);
            compacted[0].Should().BeOfType<SnapshotFact>();
            compacted[1].Should().BeSameAs(tailUpdate);

            Reset();
            await _root.ApplyFacts(compacted, toPersistedState: true);
            _root.InMemoryState.Data.Should().Be("TailValue");
        }

        [Fact]
        public void Compact_RejectsOutOfRangeCount()
        {
            var facts = new IFact[] { new Created<TFlatModel>(Guid.NewGuid(), new Dictionary<string, string> { { "Id", Guid.NewGuid().ToString() } }) };
            var snapshot = new SnapshotFact(Guid.NewGuid(), typeof(TFlatModel).AssemblyQualifiedName, 5, Array.Empty<EntitySnapshot>());
            Action act = () => FactCompactor.Compact(facts, snapshot);
            act.Should().Throw<ArgumentOutOfRangeException>();
        }
    }
}
