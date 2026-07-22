using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using Xunit;

namespace cruqs.test
{
    public class NestingStressTests
    {
        readonly Mock<IDependencyContainer> _mockContainer = new();
        readonly Mock<IWriteLocker> _mockWriteLocker = new();
        readonly InMemoryPersistingFactRepository _factRepository = new();
        AggregateInstanceProvider _provider;
        TRootAggregate _root;
        CommandMediator _mediator;

        public NestingStressTests()
        {
            Reset();
            _mockWriteLocker.Setup(wl => wl.Lock(It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<TimeSpan?>())).ReturnsAsync(true);
            _mockWriteLocker.Setup(wl => wl.Release(It.IsAny<IEnumerable<string>>())).ReturnsAsync(true);
        }

        void Reset()
        {
            _provider = new AggregateInstanceProvider(_mockContainer.Object, _factRepository, _mockWriteLocker.Object);
            _root = new TRootAggregate(_provider);
            _mediator = new CommandMediator(_provider, _factRepository);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregateRoot<TFlatModel>))).Returns(() => _root);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TFlatModel>))).Returns(() => _root);
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TNestedFlatModel>))).Returns(() => new TNestedAggregate(_provider));
            _mockContainer.Setup(c => c.GetInstance(typeof(IAggregate<TDoubleNestedFlatModel>))).Returns(() => new TDoubleNestedAggregate(_provider));
        }

        Create<TFlatModel> CreateRoot(Guid id) => new()
        {
            CommandId = Guid.NewGuid(), AggregateRootId = id, EntityId = id,
            Entity = new Dictionary<string, string>
            {
                { nameof(TFlatModel.Id), id.ToString() },
                { nameof(TFlatModel.Data), "Root" },
                { nameof(TFlatModel.Deleted), "false" },
            }
        };

        Create<TNestedFlatModel> CreateNested(Guid rootId, Guid nestedId) => new()
        {
            CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = nestedId,
            Entity = new Dictionary<string, string>
            {
                { nameof(TNestedFlatModel.Id), nestedId.ToString() },
                { nameof(TNestedFlatModel.ParentId), rootId.ToString() },
                { nameof(TNestedFlatModel.Deleted), "false" },
            }
        };

        Create<TDoubleNestedFlatModel> CreateDouble(Guid rootId, Guid nestedId, Guid doubleId) => new()
        {
            CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = doubleId,
            Entity = new Dictionary<string, string>
            {
                { nameof(TDoubleNestedFlatModel.Id), doubleId.ToString() },
                { nameof(TDoubleNestedFlatModel.ParentId), nestedId.ToString() },
                { nameof(TDoubleNestedFlatModel.DoubleNestedValue), "Valid" },
                { nameof(TDoubleNestedFlatModel.Deleted), "false" },
            }
        };

        [Fact]
        public async Task ManyChildren_CreateAndCascadeDelete()
        {
            var rootId = Guid.NewGuid();
            var nestedId = Guid.NewGuid();
            var commands = new List<ICommand> { CreateRoot(rootId), CreateNested(rootId, nestedId) };
            var doubleIds = Enumerable.Range(0, 25).Select(_ => Guid.NewGuid()).ToList();
            foreach (var id in doubleIds) commands.Add(CreateDouble(rootId, nestedId, id));

            var results = await _mediator.Execute(commands);
            results.Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);

            Reset();
            var delete = new Delete<TFlatModel> { CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = rootId };
            var deleteResults = await _mediator.Execute(new ICommand[] { delete });
            deleteResults[delete.CommandId].Status.Should().Be(ResultStatus.Success);
            var deletedIds = deleteResults[delete.CommandId].FactsGenerated.Select(f => f.EntityId).ToHashSet();
            deletedIds.Should().Contain(new[] { rootId, nestedId }.Concat(doubleIds));
        }

        [Fact]
        public async Task BatchCreateTwentyRoots_AllSucceed()
        {
            var commands = Enumerable.Range(0, 20).Select(_ => CreateRoot(Guid.NewGuid())).Cast<ICommand>().ToList();
            var results = await _mediator.Execute(commands);
            results.Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);
            results.Should().HaveCount(20);
        }

        [Fact]
        public async Task DeleteNestedThenRecreate_Works()
        {
            var rootId = Guid.NewGuid();
            var nested1 = Guid.NewGuid();
            var nested2 = Guid.NewGuid();
            await _mediator.Execute(new ICommand[] { CreateRoot(rootId), CreateNested(rootId, nested1), CreateDouble(rootId, nested1, Guid.NewGuid()) });
            Reset();
            var deleteNested = new Delete<TNestedFlatModel> { CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = nested1 };
            (await _mediator.Execute(new ICommand[] { deleteNested }))[deleteNested.CommandId].Status.Should().Be(ResultStatus.Success);
            Reset();
            (await _mediator.Execute(new ICommand[] { CreateNested(rootId, nested2) })).Values.Should().OnlyContain(r => r.Status == ResultStatus.Success);
        }

        [Fact]
        public async Task DeepGraphColdLoad_UpdateLeaf()
        {
            var rootId = Guid.NewGuid();
            var nestedId = Guid.NewGuid();
            var leafIds = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToList();
            var cmds = new List<ICommand> { CreateRoot(rootId), CreateNested(rootId, nestedId) };
            cmds.AddRange(leafIds.Select(id => CreateDouble(rootId, nestedId, id)));
            await _mediator.Execute(cmds);
            Reset();
            var update = new Update<TDoubleNestedFlatModel>
            {
                CommandId = Guid.NewGuid(), AggregateRootId = rootId, EntityId = leafIds[5],
                Updates = new Dictionary<string, string> { { nameof(TDoubleNestedFlatModel.DoubleNestedValue), "StillValid" } }
            };
            (await _mediator.Execute(new ICommand[] { update }))[update.CommandId].Status.Should().Be(ResultStatus.Success);
        }
    }
}
