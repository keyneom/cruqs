using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using cruqs.helpers;

namespace cruqs
{
    using PropertyName = System.String;
    using PropertyValue = System.String;

    public interface IFact
    {
        Guid AggregateRootId { get; }
        Guid EntityId { get; }
    }

    public interface IFact<TFlatModel> : IFact where TFlatModel : IFlatModel { }

    public interface IPersistedFact
    {
        Guid FactId { get; }
        Guid AggregateRootId { get; }
        string AggregateRootType { get; }
        Guid EntityId { get; }
        string EntityType { get; }
        DateTimeOffset CreatedAt { get; }
        Guid CreatedByUserId { get; }
        IFact Fact { get; }
    }

    public class Created<TFlatModel> : IFact<TFlatModel> where TFlatModel : IFlatModel
    {
        public Guid AggregateRootId { get; set; }
        public Guid EntityId { get; set; }
        public Dictionary<PropertyName, PropertyValue> Entity { get; set; }

        public Created() { }
        public Created(Guid aggregateRootId, Dictionary<PropertyName, PropertyValue> entity)
        {
            AggregateRootId = aggregateRootId;
            EntityId = entity["Id"].ToGuid();
            Entity = entity;
        }
    }

    public class Updated<TFlatModel> : IFact<TFlatModel> where TFlatModel : IFlatModel
    {
        public Guid AggregateRootId { get; set; }
        public Guid EntityId { get; set; }

        public Dictionary<PropertyName, PropertyValue> Updates { get; set; }

        public Updated() { }
        public Updated(Guid aggregateRootId, Guid entityId, Dictionary<PropertyName, PropertyValue> updates)
        {
            AggregateRootId = aggregateRootId;
            EntityId = entityId;
            Updates = updates;
        }
    }

    public class Deleted<TFlatModel> : IFact<TFlatModel> where TFlatModel : IFlatModel
    {
        public Guid AggregateRootId { get; set; }
        public Guid EntityId { get; set; }

        public Deleted() { }
        public Deleted(Guid aggregateRootId, Guid entityId)
        {
            AggregateRootId = aggregateRootId;
            EntityId = entityId;
        }
    }

    /// <summary>
    /// Dedicated single-property fact emitted via <see cref="ProducesFactAttribute"/>
    /// for non-delete property transitions (e.g. status changes).
    /// </summary>
    public class PropertySet<TFlatModel> : IFact<TFlatModel> where TFlatModel : IFlatModel
    {
        public Guid AggregateRootId { get; set; }
        public Guid EntityId { get; set; }
        public string PropertyName { get; set; }
        public string Value { get; set; }

        public PropertySet() { }

        public PropertySet(Guid aggregateRootId, Guid entityId, string propertyName, string value)
        {
            AggregateRootId = aggregateRootId;
            EntityId = entityId;
            PropertyName = propertyName;
            Value = value;
        }
    }

    /// <summary>
    /// Point-in-time compacted state for an aggregate root and its nested entities.
    /// Replaying <see cref="SnapshotFact"/> then the tail of facts restores equivalent state
    /// without replaying compacted history.
    /// </summary>
    public class SnapshotFact : IFact
    {
        public Guid AggregateRootId { get; set; }
        public Guid EntityId { get; set; }
        /// <summary>Assembly-qualified name of the root flat model type.</summary>
        public string RootFlatModelType { get; set; }
        /// <summary>Number of facts replaced by this snapshot (prefix length).</summary>
        public int CompactedFactCount { get; set; }
        public List<EntitySnapshot> Entities { get; set; } = new List<EntitySnapshot>();

        public SnapshotFact() { }

        public SnapshotFact(Guid aggregateRootId, string rootFlatModelType, int compactedFactCount, IEnumerable<EntitySnapshot> entities)
        {
            AggregateRootId = aggregateRootId;
            EntityId = aggregateRootId;
            RootFlatModelType = rootFlatModelType;
            CompactedFactCount = compactedFactCount;
            Entities = entities?.ToList() ?? new List<EntitySnapshot>();
        }
    }

    public class EntitySnapshot
    {
        public Guid EntityId { get; set; }
        /// <summary>Assembly-qualified flat model type name.</summary>
        public string FlatModelType { get; set; }
        /// <summary>Parent entity id when nested; null/empty for the root.</summary>
        public Guid? ParentId { get; set; }
        public Dictionary<string, string> State { get; set; } = new Dictionary<string, string>();
    }
}
