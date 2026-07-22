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
- `InMemoryFactRepository.ReplaceStream(...)` — helper for sample/test stores to atomically swap a compacted stream.

### Typical flow

1. Load aggregate (replay facts) under the write lock.
2. Optionally continue handling commands.
3. `var snapshot = FactCompactor.CreateSnapshot(root, typeof(MyRootFlatModel), root.PersistedFacts.Count);`
4. Persist snapshot via your `IFactRepository` (replace or mark compacted facts as tombstoned — repository-specific).
5. On next load, repository returns `[snapshot, ...tail]`; `ApplyFacts` restores state.

### Soft-delete policy (MVP)

Soft-deleted entities that remain reachable in the in-memory graph **are included** in the snapshot (with `Deleted=true`). Absence is not used as an implicit delete. This keeps cascade/replay semantics stable across compaction.

### Tests

- `cruqs.test/CompactionTests.cs` — nested snapshot+replay equivalence and tail retention.
- `cruqs.test/CompactionEdgeCaseTests.cs` — root-only, soft-deleted nested, double compaction, `CompactedFactCount=0`.

## Full design

### Goals

| Goal | Detail |
|------|--------|
| Faster load | Replay cost ≈ snapshot apply + tail length |
| Correctness | Post-compaction state equals full replay of original stream |
| Auditability | Compacted facts remain available in cold storage |
| Nesting | Root + HasOne/HasMany graphs restore with parent-before-child order |
| Operability | Compaction is explicit, lock-scoped, never a silent side effect of every command |

### Non-goals

- Automatic schema migration of snapshot payloads (same rules as `Created` entity bags).
- Read-model projection compaction (projectors that need full history read the archive stream).
- Cross-aggregate snapshots.

### Repository contract

```csharp
Task PersistSnapshot(Guid aggregateRootId, SnapshotFact snapshot, IReadOnlyList<IFact> tail);
Task<IReadOnlyList<IFact>> GetFactsForReplay(Guid aggregateRootId);
```

Recommended hot-store layout:

| Stream position | Content |
|-----------------|---------|
| 0 | Latest `SnapshotFact` (or none) |
| 1..n | Facts after `CompactedFactCount` |

Archive compacted facts (original prefix) in a cold table keyed by `(AggregateRootId, SnapshotFactId)`.

`InMemoryFactRepository.ReplaceStream` is the sample stand-in for `PersistSnapshot`.

### When to compact

- Threshold: more than N facts (e.g. 100–1000) or stream older than T.
- After large import/migration batches.
- Background job per aggregate type, under the same write lock as commands.
- Never compact mid-command-batch without holding the lock through persist.

### Consistency rules

1. Snapshot must be taken under the aggregate write lock.
2. `CompactedFactCount` must match the exact prefix identity. Production should store fact sequence numbers / ids, not rely on count alone if concurrent writers exist (cruqs serializes writers via `IWriteLocker`).
3. Nested entities must be captured in parent-before-child order (MVP DFS does this).
4. Soft-deleted entities remain in the snapshot while present in the graph (see policy above).
5. Schema evolution: snapshots are property bags; migrations must update snapshot payloads the same way as `Created` entities.
6. Re-compaction is allowed: a stream that already starts with `SnapshotFact` can be snapshotted again; the new snapshot replaces the whole current hot stream.

### Failure modes

| Failure | Mitigation |
|---------|------------|
| Persist snapshot fails after local compact | Keep old stream; do not delete archive until new snapshot ack |
| Tail applied against wrong snapshot | Include aggregate root id + root type on snapshot; reject mismatch on load |
| Partial nested capture | Capture under lock after all commands in the batch finish |
| Type rename / missing assembly | Store stable type names; resolve with fallback like cold-load root type |

### Streaming / projections

Compaction is a **write-model** optimization. Read-model projectors that need full history should read the archive stream, not the compacted replay stream.

### API sketch

```csharp
public interface ICompactionService
{
    Task<SnapshotFact> CompactAggregateRoot(Guid aggregateRootId, Type rootFlatModelType, CancellationToken ct = default);
}
```

Wire through a maintenance endpoint or worker. The Minimal API sample exposes fact inspection (`GET /orders/{id}/facts`) so operators can see stream length before compacting offline.

### Future enhancements

- Sequence-number based compact windows (safer than count).
- Incremental snapshots (delta of changed entities only).
- Compression of property bags.
- Metrics: facts before/after, load latency histograms.
