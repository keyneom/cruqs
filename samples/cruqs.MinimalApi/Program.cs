using cruqs;
using cruqs.AspNetCore;
using cruqs.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCruqs();
builder.Services.AddSingleton<IFactRepository>(sp =>
{
    var repo = new InMemoryFactRepository();
    repo.ResolveAggregateRootType = _ => typeof(OrderModel).AssemblyQualifiedName!;
    return repo;
});
builder.Services.AddSingleton<IWriteLocker, InMemoryWriteLocker>();
builder.Services.AddTransient<IAggregateRoot<OrderModel>, OrderAggregate>();
builder.Services.AddTransient<IAggregate<OrderModel>, OrderAggregate>();
builder.Services.AddTransient<IAggregate<LineItemModel>, LineItemAggregate>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    name = "cruqs Minimal API sample",
    endpoints = new[]
    {
        "POST /orders",
        "PATCH /orders/{id}",
        "DELETE /orders/{id}",
        "POST /orders/{orderId}/lines",
        "GET /orders/{id}/facts",
    }
}));

app.MapCruqsAggregate<OrderModel>("/orders");

app.MapPost("/orders/{orderId:guid}/lines", async (
    Guid orderId,
    CreateEntityRequest body,
    ICommandMediator mediator,
    CancellationToken ct) =>
{
    var lineId = body.EntityId == Guid.Empty ? Guid.NewGuid() : body.EntityId;
    var entity = body.Entity ?? new Dictionary<string, string>();
    entity[nameof(LineItemModel.Id)] = lineId.ToString();
    entity[nameof(LineItemModel.ParentId)] = orderId.ToString();
    if (!entity.ContainsKey(nameof(LineItemModel.Deleted)))
        entity[nameof(LineItemModel.Deleted)] = "false";

    var command = new Create<LineItemModel>
    {
        CommandId = Guid.NewGuid(),
        AggregateRootId = orderId,
        EntityId = lineId,
        Entity = entity,
    };

    var results = await mediator.Execute(new ICommand[] { command }, cancellationToken: ct);
    var result = results[command.CommandId];
    var payload = new
    {
        entityId = lineId,
        status = result.Status.ToString(),
        errors = result.StructuredErrors.Select(e => new { e.Code, e.Message, e.Target }),
    };
    return result.Status == ResultStatus.Success ? Results.Ok(payload) : Results.BadRequest(payload);
});

app.MapGet("/orders/{id:guid}/facts", async (Guid id, IFactRepository repo) =>
{
    var facts = await repo.GetAllFactsForAggregate(id);
    return Results.Ok(facts.Select(f => new
    {
        f.FactId,
        f.EntityId,
        type = f.Fact.GetType().Name,
        f.CreatedAt,
    }));
});

app.Run();

public class OrderModel : FlatModel
{
    public string Status { get; set; } = "Open";
    public string Customer { get; set; } = "";
}

public class LineItemModel : FlatModel
{
    [ForeignKey(typeof(OrderModel))]
    public Guid ParentId { get; set; }
    public string Sku { get; set; } = "";
    public int Quantity { get; set; } = 1;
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

    protected override IAggregateInstanceProvider GetFkProvider() => _provider;

    public override Task AttachToParent(bool toPersistedState) =>
        AttachToParentAggregate<LineItemAggregate, LineItemModel, OrderModel>(
            _provider, InMemoryState.ParentId, this, toPersistedState);
}
