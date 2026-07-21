using System;
using Microsoft.Extensions.DependencyInjection;

namespace cruqs.DependencyInjection
{
    /// <summary>
    /// Adapts <see cref="IServiceProvider"/> to cruqs' <see cref="IDependencyContainer"/>.
    /// </summary>
    public sealed class ServiceProviderDependencyContainer : IDependencyContainer
    {
        private readonly IServiceProvider _serviceProvider;

        public ServiceProviderDependencyContainer(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }

        public T GetInstance<T>() => _serviceProvider.GetRequiredService<T>();

        public object GetInstance(Type type) => _serviceProvider.GetRequiredService(type);
    }
}
