using System;
using Xunit;
using cruqs.helpers;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;

namespace cruqs.test
{
    public class TFlatModel : FlatModel
    {
        public string Data { get; set; }
    }

    public class TRootAggregate : AggregateRoot<TFlatModel>
    {
        public TRootAggregate(IAggregateInstanceProvider aggregateInstanceProvider) : base(aggregateInstanceProvider)
        {
            HasOne.Add(typeof(TNestedFlatModel));
        }

        public override async Task<ICommandResult> Validate(ICommandResult commandResult)
        {
            // Data cannot be Invalid
            if (InMemoryState?.Data == "Invalid")
            {
                commandResult.AddError("Data is invalid!");
            }

            return await base.Validate(commandResult);
        }
    }

    public class TNestedFlatModel : FlatModel
    {
        public Guid ParentId { get; set; }
    }

    public class TNestedAggregate : Aggregate<TNestedFlatModel>
    {
        public readonly IAggregateInstanceProvider _aggregateInstanceProvider;

        public TNestedAggregate(IAggregateInstanceProvider aggregateInstanceProvider)
        {
            _aggregateInstanceProvider = aggregateInstanceProvider;
        }

        public override async Task<ICommandResult> Validate(ICommandResult commandResult)
        {
            await base.Validate(commandResult);
            if (InMemoryState.ParentId == InMemoryState.Id)
            {
                commandResult.AddError("Id of TNestedFlatModel is the same as ParentId");
            }
            return commandResult;
        }

        public override async Task AttachToParent(bool toPersistedState)
        {
            var parentAggregate = _aggregateInstanceProvider.GetAggregate<TFlatModel>(InMemoryState.ParentId);
            await parentAggregate.AddNestedAggregate<TNestedAggregate,TNestedFlatModel>(this, toPersistedState);
        }
    }
}
