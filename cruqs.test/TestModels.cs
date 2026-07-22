using System;
using System.Threading.Tasks;

namespace cruqs.test
{
    public class TFlatModel : FlatModel
    {
        public string Data { get; set; }

        [ProducesFact(typeof(PropertySet<>))]
        public string Status { get; set; }
    }

    public class TRootAggregate : AggregateRoot<TFlatModel>, IAggregateRoot<TNestedFlatModel>
    {
        readonly IAggregateInstanceProvider _provider;

        public TRootAggregate(IAggregateInstanceProvider aggregateInstanceProvider) : base(aggregateInstanceProvider)
        {
            _provider = aggregateInstanceProvider;
            HasOne.Add(typeof(TNestedFlatModel));
        }

        protected override IAggregateInstanceProvider GetFkProvider() => _provider;

        public override async Task<ICommandResult> Validate(ICommandResult commandResult)
        {
            if (InMemoryState?.Data == "Invalid")
            {
                commandResult.AddError(CommandError.Validation("Data is invalid!", target: nameof(TFlatModel.Data)));
            }

            return await base.Validate(commandResult);
        }
    }

    public class TNestedFlatModel : FlatModel
    {
        [ForeignKey(typeof(TFlatModel))]
        public Guid ParentId { get; set; }
    }

    public class TNestedAggregate : Aggregate<TNestedFlatModel>
    {
        public readonly IAggregateInstanceProvider _aggregateInstanceProvider;

        public TNestedAggregate(IAggregateInstanceProvider aggregateInstanceProvider)
        {
            _aggregateInstanceProvider = aggregateInstanceProvider;
            HasMany.Add(typeof(TDoubleNestedFlatModel));
        }

        protected override IAggregateInstanceProvider GetFkProvider() => _aggregateInstanceProvider;

        public override Task AttachToParent(bool toPersistedState)
        {
            return AttachToParentAggregate<TNestedAggregate, TNestedFlatModel, TFlatModel>(
                _aggregateInstanceProvider, InMemoryState.ParentId, this, toPersistedState);
        }
    }

    public class TDoubleNestedFlatModel : FlatModel
    {
        [ForeignKey(typeof(TNestedFlatModel))]
        public Guid ParentId { get; set; }
        public string DoubleNestedValue { get; set; }
    }

    public class TDoubleNestedAggregate : Aggregate<TDoubleNestedFlatModel>
    {
        public readonly IAggregateInstanceProvider _aggregateInstanceProvider;

        public TDoubleNestedAggregate(IAggregateInstanceProvider aggregateInstanceProvider)
        {
            _aggregateInstanceProvider = aggregateInstanceProvider;
        }

        protected override IAggregateInstanceProvider GetFkProvider() => _aggregateInstanceProvider;

        public override Task AttachToParent(bool toPersistedState)
        {
            return AttachToParentAggregate<TDoubleNestedAggregate, TDoubleNestedFlatModel, TNestedFlatModel>(
                _aggregateInstanceProvider, InMemoryState.ParentId, this, toPersistedState);
        }

        public override async Task<ICommandResult> Validate(ICommandResult commandResult)
        {
            if (InMemoryState?.DoubleNestedValue == "Invalid")
            {
                commandResult.AddError(CommandError.Validation("DoubleNestedValue is invalid!", target: nameof(TDoubleNestedFlatModel.DoubleNestedValue)));
            }

            return await base.Validate(commandResult);
        }
    }
}
