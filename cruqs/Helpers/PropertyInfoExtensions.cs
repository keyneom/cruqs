using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Linq.Expressions;
using System.Collections.Generic;
using System.Collections.Concurrent;

namespace cruqs.helpers
{
    public static class PropertyInfoExtensions
    {
        // Lazyness and ConcurrentDictionaries are used to avoid concurrency issues, we migth be able to remove laziness for a performance increase
        private static readonly ConcurrentDictionary<Type, Lazy<Dictionary<string, PropertyInfo>>> _propInfoCache = new ConcurrentDictionary<Type, Lazy<Dictionary<string, PropertyInfo>>>();
        public static PropertyInfo GetCachedProperty(this Type type, string propertyName)
        {
            // Get our cached properties for the given type, if we haven't cached anything yet for the given type yet, then create a new dict for that type
            var typeProperties = _propInfoCache.GetOrAdd(type, (t) =>
            {
                return new Lazy<Dictionary<string, PropertyInfo>>(() =>
                {
                    return new Dictionary<string, PropertyInfo>(type.GetProperties().ToDictionary((p) =>p.Name, (p) =>p));
                });
            }).Value;
            
            return typeProperties[propertyName];
        }

        public static PropertyInfo[] GetCachedProperties(this Type type)
        {
            // Get our cached properties for the given type, if we haven't cached anything yet for the given type yet, then create a new dict for that type
            var typeProperties = _propInfoCache.GetOrAdd(type, (t) =>
            {
                return new Lazy<Dictionary<string, PropertyInfo>>(() =>
                {
                    return new Dictionary<string, PropertyInfo>(type.GetProperties().ToDictionary((p) =>p.Name, (p) =>p));
                });
            }).Value;
            
            return typeProperties.Values.ToArray();
        }

        private static readonly ConcurrentDictionary<PropertyInfo, Lazy<Delegate>> _propGetterCache = new ConcurrentDictionary<PropertyInfo, Lazy<Delegate>>();
        public static Func<T, object> PropertyGetter<T>(this PropertyInfo propertyInfo)
        {
            var propGetter = _propGetterCache.GetOrAdd(propertyInfo, (pi) => new Lazy<Delegate>(() =>
            {
                return Delegate.CreateDelegate(typeof(Func<T, object>), propertyInfo.GetGetMethod(nonPublic: true));
            }));
            
            return (Func<T, object>) propGetter.Value;
        }

        private static readonly ConcurrentDictionary<PropertyInfo, Lazy<Delegate>> _propSetterCache = new ConcurrentDictionary<PropertyInfo, Lazy<Delegate>>();
        public static Action<T, object> PropertySetter<T>(this PropertyInfo propertyInfo)
        {
            var propSetter = _propSetterCache.GetOrAdd(propertyInfo, (pi) => new Lazy<Delegate>(() =>
            {
                var instanceExpression = Expression.Parameter(propertyInfo.DeclaringType, "i");
                var argument = Expression.Parameter(typeof(object), "a");
                var setterCall = Expression.Call(instanceExpression,propertyInfo.GetSetMethod(),Expression.Convert(argument, propertyInfo.PropertyType));
                return Expression.Lambda(setterCall, instanceExpression, argument).Compile();
                // var parameterType = propertyInfo.GetSetMethod().GetParameters()[0].ParameterType;
                // var delegateType = typeof(Action<,>).MakeGenericType(typeof(T), parameterType);
                // return Delegate.CreateDelegate(delegateType, propertyInfo.GetSetMethod(), false);
            }));

            return (Action<T, object>) propSetter.Value;
        }
    }
}