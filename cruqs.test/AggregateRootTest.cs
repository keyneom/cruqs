using System;
using Xunit;
using cruqs.helpers;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Moq;
using FluentAssertions;

namespace cruqs.test
{
    public class AggregateRootTest
    {
        public Mock<IAggregateInstanceProvider> _mockInstanceProvider { get; set; }
        public TRootAggregate _rootAggregate { get; set; }
        public TNestedAggregate _nestedAggregate { get; set; }

        Guid _flatModelId;
        Create<TFlatModel> _createCommand;
        Update<TFlatModel> _updateCommand;
        Delete<TFlatModel> _deleteCommand;
        Create<TNestedFlatModel> _createNestedCommand;

        public AggregateRootTest()
        {
            // Setup if any
            _mockInstanceProvider = new Mock<IAggregateInstanceProvider>();

            _rootAggregate = new TRootAggregate(_mockInstanceProvider.Object);
            _nestedAggregate = new TNestedAggregate(_mockInstanceProvider.Object);

            _mockInstanceProvider
                .Setup(i => i.GetAggregate<TFlatModel>(It.IsAny<Guid>()))
                .Returns(_rootAggregate);
            _mockInstanceProvider
                .Setup(i => i.GetAggregate(It.Is<Lazy<Type>>((l) => l.Value == typeof(TNestedFlatModel)), It.IsAny<Guid>()))
                .Returns(_nestedAggregate);
            _mockInstanceProvider
                .Setup(i => i.GetAggregate<TNestedFlatModel>(It.IsAny<Guid>()))
                .Returns(_nestedAggregate);

            _flatModelId = Guid.NewGuid();
            _createCommand = new Create<TFlatModel>()
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = _flatModelId,
                Entity = new TFlatModel()
                {
                    Id = _flatModelId,
                    Data = "Initial Value",
                    Deleted = false
                }
            };
            _updateCommand = new Update<TFlatModel>()
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = _flatModelId,
                Updates = new Dictionary<string, string>()
                {
                    { nameof(TFlatModel.Data),"Valid" },
                }
            };
            _deleteCommand = new Delete<TFlatModel>()
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = _flatModelId,
            };
            var nestedAggregateId = Guid.NewGuid();
            _createNestedCommand = new Create<TNestedFlatModel>()
            {
                CommandId = Guid.NewGuid(),
                AggregateRootId = _flatModelId,
                EntityId = nestedAggregateId,
                Entity = new TNestedFlatModel()
                {
                    Id = nestedAggregateId,
                    ParentId = _flatModelId,
                    Deleted = false
                }
            };
        }

        public void Dispose()
        {
            // Cleanup if any
        }

        [Fact]
        public async Task CommandResultFailsIfInMemoryStateIsNull()
        {
            //while(!Debugger.IsAttached) Thread.Sleep(500);
            var commandResult = new CommandResult(Guid.Empty);
            await _rootAggregate.Validate(commandResult);
            Assert.True(commandResult.Status == ResultStatus.Failure);
        }

        [Fact]
        public async Task CreateCommandSetsInMemoryState()
        {
            //while(!Debugger.IsAttached) Thread.Sleep(500);
            var commandResult = await _rootAggregate.Handle(_createCommand);
            Assert.True(commandResult.Status == ResultStatus.Success);
            _rootAggregate.InMemoryState.ShouldBeEquivalentTo(_createCommand.Entity); 
        }

        [Fact]
        public async Task CommandResultSucceedsOnUpdate()
        {
            //while(!Debugger.IsAttached) Thread.Sleep(500);
            var createResult = await _rootAggregate.Handle(_createCommand);
            Assert.True(createResult.Status == ResultStatus.Success);
            var updateResult = await _rootAggregate.Handle(_updateCommand);
            Assert.True(updateResult.Status == ResultStatus.Success);
        }

        [Fact]
        public async Task UpdateCommandUpdatesInMemoryState()
        {
            //while(!Debugger.IsAttached) Thread.Sleep(500);
            var createResult = await _rootAggregate.Handle(_createCommand);
            var updateResult = await _rootAggregate.Handle(_updateCommand);
            Assert.Equal(_rootAggregate.InMemoryState.Data, _updateCommand.Updates[nameof(TFlatModel.Data)]);
        }

        [Fact]
        public async Task CommandResultSucceedsOnDelete()
        {
            while(!Debugger.IsAttached) Thread.Sleep(500);
            var createResult = await _rootAggregate.Handle(_createCommand);
            Assert.True(createResult.Status == ResultStatus.Success);
            var deleteResult = await _rootAggregate.Handle(_deleteCommand);
            Assert.True(deleteResult.Status == ResultStatus.Success);
        }

        [Fact]
        public async Task DeleteCommandMarksInMemoryStateAsDeleted()
        {
            //while(!Debugger.IsAttached) Thread.Sleep(500);
            var createResult = await _rootAggregate.Handle(_createCommand);
            var deleteResult = await _rootAggregate.Handle(_deleteCommand);
            Assert.True(_rootAggregate.InMemoryState.Deleted);
        }

        [Fact]
        public async Task CommandResultFailsIfDataIsInvalid()
        {
            // while(!Debugger.IsAttached) Thread.Sleep(500);
            _createCommand.Entity.Data = "Invalid";
            var commandResult = await _rootAggregate.Handle(_createCommand);
            Assert.True(commandResult.Status == ResultStatus.Failure);
        }

        [Fact]
        public async Task NestedAggregateIsAddedToParentWhenCreated()
        {
            // while(!Debugger.IsAttached) Thread.Sleep(500);
            await _rootAggregate.Handle(_createCommand);
            await _rootAggregate.Handle(_createNestedCommand); 
            Assert.True(_rootAggregate.HasOneNestedAggregates.ContainsValue(_nestedAggregate));
        }

        [Fact]
        public async Task TNestedFlatModelCannotHaveTheSameIdAsItsParent()
        {
            // while(!Debugger.IsAttached) Thread.Sleep(500);
            await _rootAggregate.Handle(_createCommand);
            _createNestedCommand.EntityId = _flatModelId;
            _createNestedCommand.Entity.Id = _flatModelId;
            var commandResult = await _rootAggregate.Handle(_createNestedCommand);
            Assert.True(commandResult.Status == ResultStatus.Failure);
        }

        [Fact]
        public async Task NestedAggregateIsRemovedFromParentWhenNestedCreateFails()
        {
            // while(!Debugger.IsAttached) Thread.Sleep(500);
            await _rootAggregate.Handle(_createCommand);
            _createNestedCommand.EntityId = _flatModelId;
            _createNestedCommand.Entity.Id = _flatModelId;
            await _rootAggregate.Handle(_createNestedCommand); 
            Assert.False(_rootAggregate.HasOneNestedAggregates.ContainsValue(_nestedAggregate));
        }
    }
}
