# cruqs

**cruqs** is a small .NET library for building CQRS apps with aggregate roots, nested aggregates, and an append-only fact (event) stream.

## Why cruqs

- **Commands → facts → state** — `Create` / `Update` / `Delete` become `Created` / `Updated` / `Deleted` facts, then apply to in-memory and persisted state.
- **Nesting** — aggregates declare `HasOne` / `HasMany` children; nested commands route through the root.
- **Compaction (MVP)** — snapshot aggregate state and compact fact prefixes for faster reload (`FactCompactor`, see [docs/COMPACTION.md](docs/COMPACTION.md)).
- **DI-friendly** — `cruqs.DependencyInjection` registers mediator + aggregate instance provider.

## Packages

| Project | Role |
|---------|------|
| `cruqs` | Core: aggregates, commands, facts, compaction, in-memory store/locker |
| `cruqs.DependencyInjection` | `AddCruqs()` for `Microsoft.Extensions.DependencyInjection` |
| `cruqs.AspNetCore` | Spike: `MapCruqsAggregate<T>()` Minimal API CRUD mapping |
| `cruqs.test` | Unit tests |
| `samples/cruqs.MinimalApi` | Order + line-item create/update/delete sample |

Target framework: **net8.0**.

## Getting started

### 1. Define flat models and aggregates

```csharp
public class OrderModel : FlatModel
{
    public string Status { get; set; }
}

public class LineItemModel : FlatModel
{
    public Guid ParentId { get; set; }  // FK-like link to parent
    public string Sku { get; set; }
}

public class OrderAggregate : AggregateRoot<OrderModel>
{
    public OrderAggregate(IAggregateInstanceProvider provider) : base(provider)
    {
        HasMany.Add(typeof(LineItemModel));
    }
}

public class LineItemAggregate : Aggregate<LineItemModel>
{
    readonly IAggregateInstanceProvider _provider;
    public LineItemAggregate(IAggregateInstanceProvider provider) => _provider = provider;

    public override Task AttachToParent(bool toPersistedState) =>
        AttachToParentAggregate<LineItemAggregate, LineItemModel, OrderModel>(
            _provider, InMemoryState.ParentId, this, toPersistedState);
}
```

`AttachToParentAggregate` validates the parent exists and is not deleted (FK-like safety).

### 2. Register services

```csharp
services.AddCruqs();
services.AddSingleton<IFactRepository, YourFactRepository>();
services.AddSingleton<IWriteLocker, YourWriteLocker>();
services.AddTransient<IAggregateRoot<OrderModel>, OrderAggregate>();
services.AddTransient<IAggregate<OrderModel>, OrderAggregate>();
services.AddTransient<IAggregate<LineItemModel>, LineItemAggregate>();
```

Register aggregates as **transient** (or factory) so each entity id gets its own instance.

### 3. Execute commands

```csharp
var results = await mediator.Execute(new ICommand[]
{
    new Create<OrderModel> { /* AggregateRootId, EntityId, Entity dict */ },
    new Create<LineItemModel> { /* AggregateRootId = order id, ParentId in Entity */ },
    new Update<OrderModel> { /* Updates dict */ },
});
```

### 4. Compact when streams get long

```csharp
var snapshot = FactCompactor.CreateSnapshot(orderRoot, typeof(OrderModel), orderRoot.PersistedFacts.Count);
var compacted = FactCompactor.Compact(orderRoot.PersistedFacts, snapshot);
// Persist compacted stream via your IFactRepository
```

## Sample flows

### Nested create + cascade delete

1. Create root, then nested (and optionally double-nested) entities in one `Execute` batch.
2. `Delete<root>` emits `Deleted` facts for **children first, then parent**.
3. Invalid `ParentId` fails with an `FK violation` error.

### Soft delete via update

`FlatModel.Deleted` is marked with `[ProducesFact(typeof(Deleted<>))]`, so updating `Deleted=true` emits cascade delete facts instead of a plain `Updated`.

### Reload after compaction

Replay `[SnapshotFact, ...tail]`; nested graphs are restored from the snapshot, then tail facts apply.

## ProducesFact (beyond Deleted)

`[ProducesFact(typeof(Deleted<>))]` on `FlatModel.Deleted` still emits cascade deletes.
Other properties can emit dedicated facts, e.g. `[ProducesFact(typeof(PropertySet<>))]` on a `Status` field — updates produce `PropertySet<T>` instead of bundling into `Updated<T>`.

## Structured errors & cancellation

`ICommandResult.StructuredErrors` carries `CommandError` values with stable codes (`validation`, `fk_violation`, `persistence`, `cancelled`, …). Legacy `Errors` strings remain populated.
`ICommandMediator.Execute(..., CancellationToken)` checks cancellation around lock/load/command/persist and always releases write locks.

## FK validation spike

`[ForeignKey(typeof(ParentModel))]` on `ParentId` plus `FkValidator` / `AttachToParentAggregate` rejects missing or deleted parents (`fk_violation`). Soft-deleted children skip FK checks so cascade deletes validate cleanly.

## AspNetCore mapping spike

```csharp
app.MapCruqsAggregate<OrderModel>("/orders");
```

See `samples/cruqs.MinimalApi` for Order/LineItem registration and nested line create.

## Build & test

```bash
dotnet test cruqs.sln
```

## Design notes

- Facts are the source of truth; `InMemoryState` / `PersistedState` are projections.
- Write locks are taken per aggregate root id for the duration of `CommandMediator.Execute`.
- Persist `IPersistedFact.AggregateRootType` as the root flat-model assembly-qualified name so nested-only commands can cold-load the correct `IAggregateRoot<>`.
