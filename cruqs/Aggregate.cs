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

        /// <summary>Optional provider for <see cref="FkValidator"/> during Validate.</summary>
        protected virtual IAggregateInstanceProvider GetFkProvider() => null;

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
                case PropertySet<TFlatModel> propertySet:
                    var single = new Dictionary<PropertyName, PropertyValue>
                    {
                        { propertySet.PropertyName, propertySet.Value }
                    };
                    typeof(TFlatModel).Update(InMemoryState, single);
                    if (toPersistedState) typeof(TFlatModel).Update(PersistedState, single);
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
        /// Properties marked with <see cref="ProducesFactAttribute"/> on an Update
        /// emit a dedicated fact and are removed from the Updated payload.
        /// Supports <see cref="Deleted{TFlatModel}"/> (cascade) and any other
        /// <see cref="IFact{TFlatModel}"/> with AggregateRootId/EntityId (plus optional
        /// PropertyName/Value setters), including <see cref="PropertySet{TFlatModel}"/>.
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
                    if (bool.TryParse(kv.Value, out var isDeleted) && isDeleted)
                    {
                        emitCascadeDelete = true;
                    }
                    else
                    {
                        remainingUpdates[kv.Key] = kv.Value;
                    }
                    continue;
                }

                var fact = CreateProducesFact(factType, update.AggregateRootId, update.EntityId, kv.Key, kv.Value);
                facts.Add(fact);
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

        /// <summary>
        /// Instantiates a custom fact type for <see cref="ProducesFactAttribute"/>.
        /// Prefers known constructors; falls back to property setters.
        /// </summary>
        protected virtual IFact CreateProducesFact(Type factType, Guid aggregateRootId, Guid entityId, string propertyName, string value)
        {
            if (factType == typeof(PropertySet<TFlatModel>) ||
                (factType.IsGenericType && factType.GetGenericTypeDefinition() == typeof(PropertySet<>)))
            {
                return new PropertySet<TFlatModel>(aggregateRootId, entityId, propertyName, value);
            }

            var ctorWithProps = factType.GetConstructor(new[] { typeof(Guid), typeof(Guid), typeof(string), typeof(string) });
            if (ctorWithProps != null)
            {
                return (IFact)ctorWithProps.Invoke(new object[] { aggregateRootId, entityId, propertyName, value });
            }

            var ctorIds = factType.GetConstructor(new[] { typeof(Guid), typeof(Guid) });
            if (ctorIds != null)
            {
                var fact = (IFact)ctorIds.Invoke(new object[] { aggregateRootId, entityId });
                TrySet(fact, "PropertyName", propertyName);
                TrySet(fact, "Value", value);
                TrySet(fact, "NewValue", value);
                return fact;
            }

            var instance = (IFact)Activator.CreateInstance(factType);
            TrySet(instance, "AggregateRootId", aggregateRootId);
            TrySet(instance, "EntityId", entityId);
            TrySet(instance, "PropertyName", propertyName);
            TrySet(instance, "Value", value);
            TrySet(instance, "NewValue", value);
            return instance;
        }

        static void TrySet(object target, string propertyName, object value)
        {
            var prop = target.GetType().GetProperty(propertyName);
            if (prop == null || !prop.CanWrite) return;
            if (prop.PropertyType.IsInstanceOfType(value) || value == null)
            {
                prop.SetValue(target, value);
                return;
            }
            if (prop.PropertyType == typeof(string) && value != null)
            {
                prop.SetValue(target, value.ToString());
            }
        }

        public virtual async Task<ICommandResult> Validate(ICommandResult commandResult)
        {
            var entityId = InMemoryState?.Id;
            if (entityId == null) commandResult.AddError(CommandError.Validation("Aggregate is null."));
            if (entityId == Guid.Empty) commandResult.AddError(CommandError.Validation("EntityId is Empty, for safety adding an error.", entityId: Guid.Empty));

            var fkProvider = GetFkProvider();
            if (fkProvider != null && InMemoryState != null)
            {
                commandResult.AddErrors(FkValidator.Validate(InMemoryState, fkProvider));
            }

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
