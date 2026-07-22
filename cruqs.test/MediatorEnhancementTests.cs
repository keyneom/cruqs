using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using Xunit;

namespace cruqs.test
{
    public class MediatorEnhancementTests
    {
        readonly Mock<IDependencyContainer> _mockContainer = new();
        readonly Mock<IFactRepository> _mockFactRepository = new();
        readonly Mock<IWriteLocker> _mockWriteLocker = new();
        readonly AggregateInstanceProvider _provider;
        readonly TRootAggregate _root;
        readonly CommandMediator _mediator;
        readonly Guid _id;
        readonly Create<TFlatModel> _create;

        public MediatorEnhancementTests()
        {
            _provider = new AggregateInstanceProvider(_mockContainer.Object, _mockFactRepository.Object, _mockWriteLocker.Object);
            _root = new TRootAggregate(_provider);
            _mediator = new CommandMediator(_provider, _mockFactRepository.Object);

            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregateRoot<TFlatModel>))).Returns(_root);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TFlatModel>))).Returns(_root);

            _mockFactRepository
                .Setup(fr => fr.GetFactsByAggregateRootIds(It.IsAny<IEnumerable<Guid>>()))
                .Returns<IEnumerable<Guid>>(ids =>
                {
                    var dict = ids.ToDictionary(
                        id => id,
                        _ => (IReadOnlyCollection<IPersistedFact>)new ReadOnlyCollection<IPersistedFact>(Array.Empty<IPersistedFact>()));
                    return Task.FromResult((IDictionary<Guid, IReadOnlyCollection<IPersistedFact>>)dict);
                });
            _mockFactRepository.Setup(fr => fr.Persist(It.IsAny<IEnumerable<IFact>>())).Returns(Task.CompletedTask);
            _mockWriteLocker.Setup(wl => wl.Lock(It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan?>())).ReturnsAsync(true);
            _mockWriteLocker.Setup(wl => wl.Release(It.IsAny<IEnumerable<string>>())).ReturnsAsync(true);

            _id = Guid.NewGuid();
            _create = new Create<TFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _id,
                EntityId = _id,
                Entity = new Dictionary<string, string>
                {
                    { nameof(TFlatModel.Id), _id.ToString() },
                    { nameof(TFlatModel.Data), "Initial Value" },
                    { nameof(TFlatModel.Deleted), "false" },
                }
            };
        }

        [Fact]
        public async Task Execute_CancelledToken_ThrowsAndReleasesLock()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var act = async () => await _mediator.Execute(new ICommand[] { _create }, cancellationToken: cts.Token);
            await act.Should().ThrowAsync<OperationCanceledException>();

            _mockWriteLocker.Verify(wl => wl.Release(It.IsAny<IEnumerable<string>>()), Times.AtLeastOnce);
        }

        [Fact]
        public async Task ValidationFailure_EmitsStructuredError()
        {
            var createInvalid = new Create<TFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _id,
                EntityId = _id,
                Entity = new Dictionary<string, string>
                {
                    { nameof(TFlatModel.Id), _id.ToString() },
                    { nameof(TFlatModel.Data), "Invalid" },
                    { nameof(TFlatModel.Deleted), "false" },
                }
            };

            var results = await _mediator.Execute(new ICommand[] { createInvalid });
            var result = results[createInvalid.CommandId];
            result.Status.Should().Be(ResultStatus.Failure);
            result.StructuredErrors.Should().Contain(e => e.Code == CommandError.CodeValidation && e.Message.Contains("Data is invalid"));
            result.Errors.Should().Contain(e => e.Contains("Data is invalid"));
        }

        [Fact]
        public async Task FkViolation_UsesStructuredFkCode()
        {
            var nested = new TNestedAggregate(_provider);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TNestedFlatModel>))).Returns(nested);

            var nestedId = Guid.NewGuid();
            var createNested = new Create<TNestedFlatModel>
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _id,
                EntityId = nestedId,
                Entity = new Dictionary<string, string>
                {
                    { nameof(TNestedFlatModel.Id), nestedId.ToString() },
                    { nameof(TNestedFlatModel.ParentId), Guid.NewGuid().ToString() },
                    { nameof(TNestedFlatModel.Deleted), "false" },
                }
            };

            var results = await _mediator.Execute(new ICommand[] { _create, createNested });
            results[createNested.CommandId].Status.Should().Be(ResultStatus.Failure);
            results[createNested.CommandId].StructuredErrors.Should()
                .Contain(e => e.Code == CommandError.CodeFkViolation);
        }

        [Fact]
        public void InMemoryWriteLocker_RejectsSecondLock()
        {
            var locker = new InMemoryWriteLocker();
            locker.Lock("a", "inst1").Result.Should().BeTrue();
            locker.Lock(new[] { "a", "b" }, "inst2").Result.Should().BeFalse();
            locker.Release("a").Result.Should().BeTrue();
            locker.Lock(new[] { "a", "b" }, "inst2").Result.Should().BeTrue();
        }

        [Fact]
        public async Task InMemoryFactRepository_PersistsAndQueries()
        {
            var repo = new InMemoryFactRepository();
            repo.ResolveAggregateRootType = _ => typeof(TFlatModel).AssemblyQualifiedName;
            var fact = new Created<TFlatModel>(_id, new Dictionary<string, string>
            {
                { "Id", _id.ToString() },
                { "Data", "x" },
                { "Deleted", "false" },
            });
            await repo.Persist(new IFact[] { fact });
            var loaded = await repo.GetFactsByAggregateRootIds(new[] { _id });
            loaded[_id].Should().ContainSingle();
            loaded[_id].First().Fact.Should().BeOfType<Created<TFlatModel>>();
        }
    }
}
