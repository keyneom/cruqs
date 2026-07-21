using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace cruqs.DependencyInjection
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Registers core cruqs services. Hosts must also register
        /// <see cref="IFactRepository"/> and <see cref="IWriteLocker"/> implementations.
        /// </summary>
        public static IServiceCollection AddCruqs(this IServiceCollection services)
        {
            if (services == null) throw new ArgumentNullException(nameof(services));

            services.TryAddSingleton<IDependencyContainer, ServiceProviderDependencyContainer>();
            services.TryAddSingleton<IAggregateInstanceProvider, AggregateInstanceProvider>();
            services.TryAddSingleton<ICommandMediator, CommandMediator>();

            return services;
        }
    }
}
