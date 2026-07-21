using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using cruqs.helpers;

namespace cruqs
{
    /// <summary>
    /// MVP helpers to snapshot aggregate state and compact a fact stream.
    /// See docs/COMPACTION.md for the full design.
    /// </summary>
    public static class FactCompactor
    {
        /// <summary>
        /// Builds a <see cref="SnapshotFact"/> from the current in-memory graph of an aggregate root.
        /// <paramref name="compactedFactCount"/> should be the number of facts being replaced
        /// (typically <c>PersistedFacts.Count</c> at compaction time).
        /// </summary>
        public static SnapshotFact CreateSnapshot(IAggregateRoot aggregateRoot, Type rootFlatModelType, int compactedFactCount)
        {
            if (aggregateRoot == null) throw new ArgumentNullException(nameof(aggregateRoot));
            if (rootFlatModelType == null) throw new ArgumentNullException(nameof(rootFlatModelType));

            var rootStateProp = aggregateRoot.GetType().GetProperty("InMemoryState");
            var rootState = rootStateProp?.GetValue(aggregateRoot) as IFlatModel;
            if (rootState == null)
                throw new InvalidOperationException("Cannot snapshot an aggregate with null InMemoryState.");

            var entities = new List<EntitySnapshot>
            {
                CaptureEntity(rootState, rootFlatModelType, parentId: null)
            };

            CaptureNested(aggregateRoot, entities);
            return new SnapshotFact(rootState.Id, rootFlatModelType.AssemblyQualifiedName, compactedFactCount, entities);
        }

        /// <summary>
        /// Replaces the compacted prefix of <paramref name="facts"/> with <paramref name="snapshot"/>.
        /// Returns [snapshot] + facts.Skip(snapshot.CompactedFactCount).
        /// </summary>
        public static IReadOnlyList<IFact> Compact(IReadOnlyList<IFact> facts, SnapshotFact snapshot)
        {
            if (facts == null) throw new ArgumentNullException(nameof(facts));
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (snapshot.CompactedFactCount < 0 || snapshot.CompactedFactCount > facts.Count)
                throw new ArgumentOutOfRangeException(nameof(snapshot), "CompactedFactCount must be within the facts list bounds.");

            var result = new List<IFact>(1 + facts.Count - snapshot.CompactedFactCount)
            {
                snapshot
            };
            for (var i = snapshot.CompactedFactCount; i < facts.Count; i++)
            {
                result.Add(facts[i]);
            }
            return result;
        }

        /// <summary>
        /// Convenience: snapshot current state and compact the provided fact list.
        /// </summary>
        public static IReadOnlyList<IFact> SnapshotAndCompact(IAggregateRoot aggregateRoot, Type rootFlatModelType, IReadOnlyList<IFact> facts)
        {
            var snapshot = CreateSnapshot(aggregateRoot, rootFlatModelType, facts.Count);
            return Compact(facts, snapshot);
        }

        static EntitySnapshot CaptureEntity(IFlatModel state, Type flatModelType, Guid? parentId)
        {
            var dict = new Dictionary<string, string>();
            foreach (var prop in flatModelType.GetCachedProperties().Values)
            {
                var value = prop.GetValue(state);
                dict[prop.Name] = value?.ToString() ?? string.Empty;
            }
            return new EntitySnapshot
            {
                EntityId = state.Id,
                FlatModelType = flatModelType.AssemblyQualifiedName,
                ParentId = parentId,
                State = dict
            };
        }

        static void CaptureNested(IAggregate aggregate, List<EntitySnapshot> entities)
        {
            var type = aggregate.GetType();
            // Walk HasOneNestedAggregates / HasManyNestedAggregates via public fields on Aggregate<T>
            var hasOneField = FindField(type, "HasOneNestedAggregates");
            var hasManyField = FindField(type, "HasManyNestedAggregates");

            if (hasOneField?.GetValue(aggregate) is System.Collections.IDictionary hasOne)
            {
                foreach (System.Collections.DictionaryEntry entry in hasOne)
                {
                    var nested = (IAggregate)entry.Value;
                    CaptureOneNested(nested, entities);
                }
            }

            if (hasManyField?.GetValue(aggregate) is System.Collections.IDictionary hasMany)
            {
                foreach (System.Collections.DictionaryEntry group in hasMany)
                {
                    if (group.Value is System.Collections.IDictionary byId)
                    {
                        foreach (System.Collections.DictionaryEntry entry in byId)
                        {
                            var nested = (IAggregate)entry.Value;
                            CaptureOneNested(nested, entities);
                        }
                    }
                }
            }
        }

        static void CaptureOneNested(IAggregate nested, List<EntitySnapshot> entities)
        {
            var stateProp = nested.GetType().GetProperty("InMemoryState");
            var state = stateProp?.GetValue(nested) as IFlatModel;
            if (state == null) return;

            var flatModelType = state.GetType();
            Guid? parentId = null;
            var parentProp = flatModelType.GetProperty("ParentId");
            if (parentProp != null && parentProp.PropertyType == typeof(Guid))
            {
                parentId = (Guid)parentProp.GetValue(state);
            }

            entities.Add(CaptureEntity(state, flatModelType, parentId));
            CaptureNested(nested, entities);
        }

        static FieldInfo FindField(Type type, string name)
        {
            while (type != null)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null) return field;
                type = type.BaseType;
            }
            return null;
        }
    }
}
