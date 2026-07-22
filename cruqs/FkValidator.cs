using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using cruqs.helpers;

namespace cruqs
{
    /// <summary>
    /// Spike: validates properties marked with <see cref="ForeignKeyAttribute"/>
    /// against live aggregates in the current <see cref="IAggregateInstanceProvider"/> scope.
    /// </summary>
    public static class FkValidator
    {
        public static IReadOnlyList<CommandError> Validate(IFlatModel state, IAggregateInstanceProvider provider)
        {
            var errors = new List<CommandError>();
            if (state == null || provider == null) return errors;
            // Soft-deleted entities keep ParentId but must not fail FK checks during cascade delete validation.
            if (state.Deleted) return errors;

            var type = state.GetType();
            foreach (var prop in type.GetCachedProperties().Values)
            {
                var fk = prop.GetCustomAttribute<ForeignKeyAttribute>(inherit: true);
                if (fk == null) continue;
                if (prop.PropertyType != typeof(Guid)) continue;

                var parentId = (Guid)prop.GetValue(state);
                if (parentId == Guid.Empty)
                {
                    errors.Add(CommandError.FkViolation(
                        $"FK violation: {type.Name}.{prop.Name} is empty.",
                        target: prop.Name,
                        entityId: state.Id));
                    continue;
                }

                var parent = provider.GetAggregate(new Lazy<Type>(() => fk.ParentFlatModelType), parentId);
                var parentStateProp = parent?.GetType().GetProperty("InMemoryState");
                var parentState = parentStateProp?.GetValue(parent) as IFlatModel;

                if (parent == null || parentState == null || parentState.Id != parentId)
                {
                    errors.Add(CommandError.FkViolation(
                        $"FK violation: parent {parentId} of type {fk.ParentFlatModelType.Name} does not exist.",
                        target: prop.Name,
                        entityId: state.Id));
                    continue;
                }

                if (parentState.Deleted)
                {
                    errors.Add(CommandError.FkViolation(
                        $"FK violation: parent {parentId} is deleted.",
                        target: prop.Name,
                        entityId: state.Id));
                }
            }

            return errors;
        }
    }
}
