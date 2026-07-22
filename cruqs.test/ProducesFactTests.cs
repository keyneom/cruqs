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
    public class ProducesFactTests
    {
        readonly Mock<IDependencyContainer> _mockContainer = new();
        readonly Mock<IFactRepository> _mockFactRepository = new();
        readonly Mock<IWriteLocker> _mockWriteLocker = new();
        readonly AggregateInstanceProvider _aggregateInstanceProvider;
        readonly TRootAggregate _rootAggregate;
        readonly CommandMediator _commandMediator;
        readonly Guid _flatModelId;
        readonly Create<TFlatModel> _createCommand;

        public ProducesFactTests()
        {
            _aggregateInstanceProvider = new AggregateInstanceProvider(_mockContainer.Object, _mockFactRepository.Object, _mockWriteLocker.Object);
            _rootAggregate = new TRootAggregate(_aggregateInstanceProvider);
            _commandMediator = new CommandMediator(_aggregateInstanceProvider, _mockFactRepository.Object);

            _mockContainer.Setup(c => c.GetInstance<IAggregate<TFlatModel>>()).Returns(_rootAggregate);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TFlatModel>))).Returns(_rootAggregate);
            _mockContainer.Setup(c => c.GetInstance<IAggregateRoot<TFlatModel>>()).Returns(_rootAggregate);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregateRoot<TFlatModel>))).Returns(_rootAggregate);

            _mockFactRepository
                .Setup(fr => fr.GetFactsByAggregateRootIds(It.IsAny<IEnumerable<Guid>>()))
                .Returns<IEnumerable<Guid>>(ids =>
                {
                    var dict = ids.ToDictionary(
                        id => id,
                        _ => (IReadOnlyCollection<IPersistedFact>)new ReadOnlyCollection<IPersistedFact>(Array.Empty<IPersistedFact>()));
                    return Task.FromResult((IDictionary<Guid, IReadOnlyCollection<IPersistedFact>>)dict);
                });
            _mockFactRepository
                .Setup(fr => fr.Persist(It.IsAny<IEnumerable<IFact>>()))
                .Returns(Task.CompletedTask);

            _mockWriteLocker
                .Setup(wl => wl.Lock(It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan?>()))
                .ReturnsAsync(true);
            _mockWriteLocker
                .Setup(wl => wl.Release(It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync(true);

            _flatModelId = Guid.NewGuid();
            _createCommand = new Create<TFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = _flatModelId,
                Entity = new Dictionary<string, string>
                {
                    { nameof(TFlatModel.Id), _flatModelId.ToString() },
                    { nameof(TFlatModel.Data), "Initial Value" },
                    { nameof(TFlatModel.Deleted), "false" },
                }
            };
        }

        [Fact]
        public async Task UpdateSettingDeletedTrue_ProducesDeletedFact()
        {
            var update = new Update<TFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = _flatModelId,
                Updates = new Dictionary<string, string>
                {
                    { nameof(TFlatModel.Deleted), "true" },
                }
            };

            var results = await _commandMediator.Execute(new ICommand[] { _createCommand, update });
            results.Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);

            var updateFacts = results[update.CommandId].FactsGenerated.ToList();
            updateFacts.Should().ContainSingle(f => f is Deleted<TFlatModel>);
            updateFacts.Should().NotContain(f => f is Updated<TFlatModel>);
            _rootAggregate.InMemoryState.Deleted.Should().BeTrue();
        }

        [Fact]
        public async Task UpdateWithDataAndDeleted_ProducesUpdatedAndDeletedFacts()
        {
            var update = new Update<TFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = _flatModelId,
                Updates = new Dictionary<string, string>
                {
                    { nameof(TFlatModel.Data), "Valid" },
                    { nameof(TFlatModel.Deleted), "true" },
                }
            };

            var results = await _commandMediator.Execute(new ICommand[] { _createCommand, update });
            results.Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);

            var updateFacts = results[update.CommandId].FactsGenerated.ToList();
            updateFacts.OfType<Deleted<TFlatModel>>().Should().ContainSingle();
            updateFacts.OfType<Updated<TFlatModel>>().Should().ContainSingle()
                .Which.Updates.Should().ContainKey(nameof(TFlatModel.Data))
                .And.NotContainKey(nameof(TFlatModel.Deleted));
        }

        [Fact]
        public async Task UpdateWithoutProducesFactProperty_StillEmitsOnlyUpdated()
        {
            var update = new Update<TFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = _flatModelId,
                Updates = new Dictionary<string, string>
                {
                    { nameof(TFlatModel.Data), "Valid" },
                }
            };

            var results = await _commandMediator.Execute(new ICommand[] { _createCommand, update });
            results.Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);

            var updateFacts = results[update.CommandId].FactsGenerated.ToList();
            updateFacts.Should().ContainSingle(f => f is Updated<TFlatModel>);
            updateFacts.Should().NotContain(f => f is Deleted<TFlatModel>);
        }

        [Fact]
        public async Task UpdateStatus_ProducesPropertySetFact()
        {
            var update = new Update<TFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = _flatModelId,
                Updates = new Dictionary<string, string>
                {
                    { nameof(TFlatModel.Status), "Shipped" },
                }
            };

            var results = await _commandMediator.Execute(new ICommand[] { _createCommand, update });
            results.Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);

            var updateFacts = results[update.CommandId].FactsGenerated.ToList();
            updateFacts.Should().ContainSingle(f => f is PropertySet<TFlatModel>);
            updateFacts.Should().NotContain(f => f is Updated<TFlatModel>);
            var propertySet = updateFacts.OfType<PropertySet<TFlatModel>>().Single();
            propertySet.PropertyName.Should().Be(nameof(TFlatModel.Status));
            propertySet.Value.Should().Be("Shipped");
            _rootAggregate.InMemoryState.Status.Should().Be("Shipped");
        }

        [Fact]
        public async Task UpdateStatusAndData_ProducesPropertySetAndUpdated()
        {
            var update = new Update<TFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = _flatModelId,
                Updates = new Dictionary<string, string>
                {
                    { nameof(TFlatModel.Data), "Valid" },
                    { nameof(TFlatModel.Status), "Open" },
                }
            };

            var results = await _commandMediator.Execute(new ICommand[] { _createCommand, update });
            results.Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);

            var updateFacts = results[update.CommandId].FactsGenerated.ToList();
            updateFacts.OfType<PropertySet<TFlatModel>>().Should().ContainSingle();
            updateFacts.OfType<Updated<TFlatModel>>().Should().ContainSingle()
                .Which.Updates.Should().ContainKey(nameof(TFlatModel.Data))
                .And.NotContainKey(nameof(TFlatModel.Status));
        }

    }
}