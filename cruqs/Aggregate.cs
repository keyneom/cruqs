using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Collections.Generic;
using cruqs.helpers;
using System.Linq;
using System.Reflection;

namespace cruqs
{
    using PropertyName = System.String;
    using PropertyValue = System.String;

    public interface IAggregate
    {
        Task<ICommandResult> Validate(ICommandResult commandResult);

        Task AttachToParent(bool toPersistedState);
        void ResetNestedAggregates();
        Task AddNestedAggregate<TNestedAggregate, TNestedFlatModel>(TNestedAggregate nestedAggregate, bool toPersistedState) where TNestedAggregate : Aggregate<TNestedFlatModel> where TNestedFlatModel : class, IFlatModel;
        Task CollectCascadeDeleteFacts(Guid aggregateRootId, List<IFact> facts);

        Task<IEnumerable<IFact>> GetFacts(ICommand command);
        Task ApplyFact(IFact fact, bool toPersistedState);
        Task ApplyFacts(IEnumerable<IFact> facts, bool toPersistedState);
    }

    public interface IAggregate<TFlatModel> : IAggregate where TFlatModel : IFlatModel
    {
        TFlatModel InMemoryState { get; }
        TFlatModel PersistedState { get; }
    }

    public abstract class Aggregate<TFlatModel> : IAggregate<TFlatModel> where TFlatModel : IFlatModel
    {
        public TFlatModel InMemoryState { get; set; }
        public TFlatModel PersistedState { get; set; }

        public HashSet<Type> HasOne = new HashSet<Type>();
        public Dictionary<Type, IAggregate> HasOneNestedAggregates = new Dictionary<Type, IAggregate>();
        public Dictionary<Type, IAggregate> HasOnePersistedNestedAggregates = new Dictionary<Type, IAggregate>();
        public HashSet<Type> HasMany = new HashSet<Type>();
        public Dictionary<Type, Dictionary<Guid, IAggregate>> HasManyNestedAggregates = new Dictionary<Type, Dictionary<Guid, IAggregate>>();
        public Dictionary<Type, Dictionary<Guid, IAggregate>> HasManyPersistedNestedAggregates = new Dictionary<Type, Dictionary<Guid, IAggregate>>();

        public virtual Task AddNestedAggregate<TNestedAggregate, TNestedFlatModel>(TNestedAggregate nestedAggregate, bool toPersistedState) where TNestedAggregate : Aggregate<TNestedFlatModel> where TNestedFlatModel : class, IFlatModel
        {
            if (HasOne.Contains(typeof(TNestedFlatModel)))
            {
                HasOneNestedAggregates[typeof(TNestedFlatModel)] = nestedAggregate;
                if (toPersistedState) HasOnePersistedNestedAggregates[typeof(TNestedFlatModel)] = nestedAggregate;
            }
            else if (HasMany.Contains(typeof(TNestedFlatModel)))
            {
                if (!HasManyNestedAggregates.TryGetValue(typeof(TNestedFlatModel), out var existingNestedAggregates))
                {
                    HasManyNestedAggregates[typeof(TNestedFlatModel)] = existingNestedAggregates = new Dictionary<Guid, IAggregate>();
                }
                existingNestedAggregates[nestedAggregate.InMemoryState.Id] = nestedAggregate;

                if (toPersistedState)
                {
                    if (!HasManyPersistedNestedAggregates.TryGetValue(typeof(TNestedFlatModel), out var existingPersistedNestedAggregates)) HasManyPersistedNestedAggregates[typeof(TNestedFlatModel)] = existingPersistedNestedAggregates = new Dictionary<Guid, IAggregate>();
                    existingPersistedNestedAggregates[nestedAggregate.InMemoryState.Id] = nestedAggregate;
                }
            }
            else
            {
                throw new NotImplementedException($"The NestedAggregate for the FlatModel: {typeof(TNestedFlatModel)} is neither in the HasOne nor in the HasMany sets. You probably want to add it to one of the two in order to get things working. If neither of those fit the situation well then you'll want to override and probably call this base method after and special casing.");
            }
            return Task.CompletedTask;
        }

        public virtual void ResetNestedAggregates()
        {
            foreach (var nestedAggregate in HasOneNestedAggregates.Values)
            {
                nestedAggregate.ResetNestedAggregates();
            }
            HasOneNestedAggregates.Clear();
            HasOnePersistedNestedAggregates.Clear();

            foreach (var nestedAggregateDictionary in HasManyNestedAggregates.Values)
            {
                foreach (var nestedAggregate in nestedAggregateDictionary.Values)
                {
                    nestedAggregate.ResetNestedAggregates();
                }
                nestedAggregateDictionary.Clear();
            }
            HasManyNestedAggregates.Clear();
            HasManyPersistedNestedAggregates.Clear();
        }

        /// <summary>
        /// Validates ParentId against a live parent aggregate, then attaches under that parent.
        /// Call from nested <see cref="AttachToParent"/> implementations for FK-like checks.
        /// </summary>
        protected async Task AttachToParentAggregate<TNestedAggregate, TNestedFlatModel, TParentFlatModel>(
            IAggregateInstanceProvider provider,
            Guid parentId,
            TNestedAggregate self,
            bool toPersistedState)
            where TNestedAggregate : Aggregate<TNestedFlatModel>
            where TNestedFlatModel : class, IFlatModel
            where TParentFlatModel : class, IFlatModel
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            if (parentId == Guid.Empty)
                throw new InvalidOperationException($"FK violation: {typeof(TNestedFlatModel).Name} ParentId is empty.");

            var parent = provider.GetAggregate<TParentFlatModel>(parentId);
            if (parent == null || parent.InMemoryState == null || parent.InMemoryState.Id != parentId)
                throw new InvalidOperationException($"FK violation: parent {parentId} of type {typeof(TParentFlatModel).Name} does not exist.");
            if (parent.InMemoryState.Deleted)
                throw new InvalidOperationException($"FK violation: parent {parentId} is deleted.");

            await parent.AddNestedAggregate<TNestedAggregate, TNestedFlatModel>(self, toPersistedState);
        }

        public virtual async Task CollectCascadeDeleteFacts(Guid aggregateRootId, List<IFact> facts)
        {
            foreach (var nestedAggregate in HasOneNestedAggregates.Values.ToList())
            {
                await nestedAggregate.CollectCascadeDeleteFacts(aggregateRootId, facts);
            }

            foreach (var nestedAggregateGrouping in HasManyNestedAggregates.Values.ToList())
            {
                foreach (var nestedAggregate in nestedAggregateGrouping.Values.ToList())
                {
                    await nestedAggregate.CollectCascadeDeleteFacts(aggregateRootId, facts);
                }
            }

            if (InMemoryState != null && !InMemoryState.Deleted)
            {
                facts.Add(new Deleted<TFlatModel>(aggregateRootId, InMemoryState.Id));
            }
        }

        public virtual async Task ApplyFacts(IEnumerable<IFact> facts, bool toPersistedState)
        {
            foreach (var fact in facts)
            {
                await ApplyFact(fact, toPersistedState: toPersistedState);
            }
        }

        public virtual Task ApplyFact(IFact fact, bool toPersistedState)
        {
            switch (fact)
            {
                case Created<TFlatModel> created:
                    InMemoryState = typeof(TFlatModel).Create<TFlatModel>(created.Entity);
                    PersistedState = toPersistedState ? typeof(TFlatModel).Create<TFlatModel>(created.Entity) : PersistedState;
                    break;
                case Updated<TFlatModel> updated:
                    typeof(TFlatModel).Update(InMemoryState, updated.Updates);
                    if (toPersistedState) typeof(TFlatModel).Update(PersistedState, updated.Updates);
                    break;
                case Deleted<TFlatModel> deleted:
                    InMemoryState.Deleted = true;
                    if (PersistedState != null) PersistedState.Deleted = toPersistedState ? true : PersistedState.Deleted;
                    break;
                default:
                    throw new NotImplementedException($"Unknown fact type: {fact.GetType()}. You will need to override to add support!");
            }
            return Task.CompletedTask;
        }

        public abstract Task AttachToParent(bool toPersistedState);

        public virtual async Task<IEnumerable<IFact>> GetFacts(ICommand command)
        {
            var facts = new List<IFact>();

            switch (command)
            {
                case Create<TFlatModel> create:
                    facts.Add(new Created<TFlatModel>(create.AggregateRootId, create.Entity));
                    break;
                case Update<TFlatModel> update:
                    facts.AddRange(await GetFactsFromUpdateAsync(update));
                    break;
                case Delete<TFlatModel> delete:
                    await CollectCascadeDeleteFacts(delete.AggregateRootId, facts);
                    break;
                default:
                    throw new NotImplementedException($"Unknown command type: {command.GetType()}. You will need to override to add support!");
            }

            return facts;
        }

        /// <summary>
        /// Spike: properties marked with <see cref="ProducesFactAttribute"/> on an Update
        /// emit a dedicated fact (e.g. Deleted) and are removed from the Updated payload.
        /// </summary>
        protected virtual async Task<IEnumerable<IFact>> GetFactsFromUpdateAsync(Update<TFlatModel> update)
        {
            var facts = new List<IFact>();
            var remainingUpdates = new Dictionary<PropertyName, PropertyValue>();
            var emitCascadeDelete = false;

            foreach (var kv in update.Updates)
            {
                PropertyInfo propertyInfo;
                try
                {
                    propertyInfo = typeof(TFlatModel).GetCachedProperty(kv.Key);
                }
                catch
                {
                    remainingUpdates[kv.Key] = kv.Value;
                    continue;
                }

                var producesFact = propertyInfo.GetCustomAttribute<ProducesFactAttribute>(inherit: true);
                if (producesFact == null)
                {
                    remainingUpdates[kv.Key] = kv.Value;
                    continue;
                }

                var factType = producesFact.FactType;
                if (factType.IsGenericTypeDefinition)
                {
                    factType = factType.MakeGenericType(typeof(TFlatModel));
                }

                if (factType == typeof(Deleted<TFlatModel>) ||
                    (factType.IsGenericType && factType.GetGenericTypeDefinition() == typeof(Deleted<>)))
                {
                    // Only emit Deleted when the update is setting Deleted to true
                    if (bool.TryParse(kv.Value, out var isDeleted) && isDeleted)
                    {
                        emitCascadeDelete = true;
                    }
                    else
                    {
                        remainingUpdates[kv.Key] = kv.Value;
                    }
                }
                else
                {
                    throw new NotImplementedException($"ProducesFact spike does not yet support fact type {factType}.");
                }
            }

            if (emitCascadeDelete)
            {
                await CollectCascadeDeleteFacts(update.AggregateRootId, facts);
            }

            if (remainingUpdates.Count > 0)
            {
                facts.Add(new Updated<TFlatModel>(update.AggregateRootId, update.EntityId, remainingUpdates));
            }

            return facts;
        }

        public virtual async Task<ICommandResult> Validate(ICommandResult commandResult)
        {
            var entityId = InMemoryState?.Id;
            if (entityId == null) commandResult.AddError("Aggregate is null.");
            if (entityId == Guid.Empty) commandResult.AddError("EntityId is Empty, for safety adding an error.");

            // Each Aggregate ensures that all of it's children are validated as well
            foreach (var nestedAggregate in HasOneNestedAggregates.Values)
            {
                await nestedAggregate.Validate(commandResult);
            }

            foreach (var nestedAggregateGrouping in HasManyNestedAggregates.Values)
            {
                foreach (var nestedAggregate in nestedAggregateGrouping.Values)
                {
                    await nestedAggregate.Validate(commandResult);
                }
            }

            return commandResult;
        }
    }
}
