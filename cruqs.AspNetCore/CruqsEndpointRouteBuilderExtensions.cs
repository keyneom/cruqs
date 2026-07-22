using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace cruqs.AspNetCore
{
    /// <summary>
    /// Spike: maps Create / Update / Delete Minimal API endpoints for a flat-model aggregate.
    /// Hosts must register <see cref="IAggregateRoot{TFlatModel}"/> / <see cref="IAggregate{TFlatModel}"/>.
    /// </summary>
    public static class CruqsEndpointRouteBuilderExtensions
    {
        public static RouteGroupBuilder MapCruqsAggregate<TFlatModel>(
            this IEndpointRouteBuilder endpoints,
            string prefix)
            where TFlatModel : class, IFlatModel
        {
            var group = endpoints.MapGroup(prefix);

            group.MapPost("/", async (CreateEntityRequest body, ICommandMediator mediator, CancellationToken ct) =>
            {
                var id = body.EntityId == Guid.Empty ? Guid.NewGuid() : body.EntityId;
                var entity = body.Entity ?? new Dictionary<string, string>();
                entity[nameof(IFlatModel.Id)] = id.ToString();
                if (!entity.ContainsKey(nameof(IFlatModel.Deleted)))
                    entity[nameof(IFlatModel.Deleted)] = "false";

                var command = new Create<TFlatModel>
                {
                    CommandId = Guid.NewGuid(),
                    AggregateRootId = body.AggregateRootId == Guid.Empty ? id : body.AggregateRootId,
                    EntityId = id,
                    Entity = entity,
                };

                var results = await mediator.Execute(new ICommand[] { command }, cancellationToken: ct);
                return ToHttpResult(results[command.CommandId], id);
            });

            group.MapPatch("/{entityId:guid}", async (Guid entityId, UpdateEntityRequest body, ICommandMediator mediator, CancellationToken ct) =>
            {
                var command = new Update<TFlatModel>
                {
                    CommandId = Guid.NewGuid(),
                    AggregateRootId = body.AggregateRootId == Guid.Empty ? entityId : body.AggregateRootId,
                    EntityId = entityId,
                    Updates = body.Updates ?? new Dictionary<string, string>(),
                };

                var results = await mediator.Execute(new ICommand[] { command }, cancellationToken: ct);
                return ToHttpResult(results[command.CommandId], entityId);
            });

            group.MapDelete("/{entityId:guid}", async (Guid entityId, Guid? aggregateRootId, ICommandMediator mediator, CancellationToken ct) =>
            {
                var rootId = aggregateRootId ?? entityId;
                var command = new Delete<TFlatModel>
                {
                    CommandId = Guid.NewGuid(),
                    AggregateRootId = rootId,
                    EntityId = entityId,
                };

                var results = await mediator.Execute(new ICommand[] { command }, cancellationToken: ct);
                return ToHttpResult(results[command.CommandId], entityId);
            });

            return group;
        }

        static IResult ToHttpResult(ICommandResult result, Guid entityId)
        {
            var payload = new
            {
                entityId,
                status = result.Status.ToString(),
                facts = result.FactsGenerated?.Select(f => f.GetType().Name).ToArray() ?? Array.Empty<string>(),
                errors = result.StructuredErrors.Select(e => new { e.Code, e.Message, e.Target, e.EntityId }).ToArray(),
                warnings = result.Warnings,
            };

            return result.Status switch
            {
                ResultStatus.Success => Results.Ok(payload),
                ResultStatus.Warning => Results.Ok(payload),
                _ => Results.BadRequest(payload),
            };
        }
    }

    public sealed class CreateEntityRequest
    {
        public Guid AggregateRootId { get; set; }
        public Guid EntityId { get; set; }
        public Dictionary<string, string>? Entity { get; set; }
    }

    public sealed class UpdateEntityRequest
    {
        public Guid AggregateRootId { get; set; }
        public Dictionary<string, string>? Updates { get; set; }
    }
}
