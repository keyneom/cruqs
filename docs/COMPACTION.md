# Event compaction & snapshots

## Problem

CQRS/event-sourced aggregates replay their full fact stream on every load. As streams grow, load latency and memory grow with them. Compaction replaces a long prefix of facts with a single **snapshot** of aggregate state so reload becomes `snapshot + tail`.

## MVP (implemented)

### Types

- `SnapshotFact` — stores entity states for the root and nested flat models, plus `CompactedFactCount` (how many facts the snapshot replaces).
- `EntitySnapshot` — one flat-model row: id, type, optional `ParentId`, and property bag.
- `FactCompactor.CreateSnapshot(root, rootFlatModelType, compactedFactCount)` — walks `HasOne` / `HasMany` nested aggregates and captures `InMemoryState`.
- `FactCompactor.Compact(facts, snapshot)` — returns `[snapshot] + facts.Skip(CompactedFactCount)`.
- `FactCompactor.SnapshotAndCompact(...)` — snapshot at "now" and replace the entire list.
- `AggregateRoot.ApplyFact(SnapshotFact)` — resets nested graphs and restores entities in snapshot order (parents before children), then tail facts apply normally.

### Typical flow

1. Load aggregate (replay facts).
2. Optionally continue handling commands.
3. `var snapshot = FactCompactor.CreateSnapshot(root, typeof(MyRootFlatModel), root.PersistedFacts.Count);`
4. Persist snapshot via your `IFactRepository` (replace or mark compacted facts as tombstoned — repository-specific).
5. On next load, repository returns `[snapshot, ...tail]`; `ApplyFacts` restores state.

### Tests

See `cruqs.test/CompactionTests.cs` for snapshot+replay equivalence and tail retention.

## Full design (next steps)

### Repository contract

Extend `IFactRepository` with something like:

```csharp
Task PersistSnapshot(Guid aggregateRootId, SnapshotFact snapshot, IReadOnlyList<IFact> tail);
Task<IReadOnlyList<IFact>> GetFactsForReplay(Guid aggregateRootId);
```

Recommended storage model:

| Stream position | Content |
|-----------------|---------|
| 0 | Latest `SnapshotFact` (or none) |
| 1..n | Facts after `CompactedFactCount` |

Keep compacted facts for audit in a cold store / archive table; do not feed them to replay.

### When to compact

- Threshold: e.g. more than N facts or stream older than T.
- After commands that do not need fine-grained history for business rules.
- Background job per aggregate type, under the same write lock as commands.

### Consistency rules

1. Snapshot must be taken under the aggregate write lock.
2. `CompactedFactCount` must match the exact prefix identity (use fact ids/sequence, not only count, in production).
3. Nested entities must be captured in parent-before-child order (MVP DFS does this).
4. Soft-deleted entities should still appear in the snapshot if they remain in the graph (or omit them and rely on absence — pick one policy and stick to it).
5. Schema evolution: snapshots are property bags; migrations must update snapshot payloads the same way as `Created` entities.

### Streaming / projections

Compaction is a **write-model** optimization. Read-model projectors that need full history should read the archive stream, not the compacted replay stream.

### API sketch (future)

```csharp
public interface ICompactionService
{
    Task<SnapshotFact> CompactAggregateRoot(Guid aggregateRootId, Type rootFlatModelType);
}
```

Wire this through `CommandMediator` or a dedicated maintenance endpoint, never as a silent side effect of every command.
