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
        private static readonly Dictionary<Type, Dictionary<string, PropertyInfo>> _propInfoCache = new Dictionary<Type, Dictionary<string, PropertyInfo>>(31);
        public static PropertyInfo GetCachedProperty(this Type type, string propertyName)
        {
            // Get our cached properties for the given type, if we haven't cached anything yet for the given type yet, then create a new dict for that type
            try
            {
                return _propInfoCache[type][propertyName];
            }
            catch(Exception ex)
            {
                 var propInfo = _propInfoCache[type] = type.GetProperties().ToDictionary((p) =>p.Name, (p) =>p);
                return propInfo[propertyName];
            }
        }

        public static Dictionary<string, PropertyInfo> GetCachedProperties(this Type type)
        {
            // Get our cached properties for the given type, if we haven't cached anything yet for the given type yet, then create a new dict for that type
            try{
                return _propInfoCache[type];
            }
            catch(Exception ex)
            {
                var propInfos = _propInfoCache[type] = type.GetProperties().ToDictionary((p) =>p.Name, (p) =>p);
                return propInfos;
            }
        }

        private static readonly Dictionary<PropertyInfo, Delegate> _propGetterCache = new Dictionary<PropertyInfo, Delegate>(31);
        public static Func<T, object> PropertyGetter<T>(this PropertyInfo propertyInfo)
        {
            try
            {
                return (Func<T, object>) _propGetterCache[propertyInfo];
            }
            catch(Exception ex)
            {
                var getterDelegate = _propGetterCache[propertyInfo] = Delegate.CreateDelegate(typeof(Func<T, object>), propertyInfo.GetGetMethod(nonPublic: true));
                return (Func<T, object>) getterDelegate;
            }
        }

        private static readonly Dictionary<PropertyInfo, Delegate> _propSetterCache = new Dictionary<PropertyInfo, Delegate>(31);
        public static Action<T, object> PropertySetter<T>(this PropertyInfo propertyInfo)
        {
            try{
                return (Action<T, object>) _propSetterCache[propertyInfo];
            }
            catch(Exception ex)
            {

                var instanceExpression = Expression.Parameter(propertyInfo.DeclaringType, "i");
                var argument = Expression.Parameter(typeof(object), "a");
                var setterCall = Expression.Call(instanceExpression,propertyInfo.GetSetMethod(),Expression.Convert(argument, propertyInfo.PropertyType));
                var setterDelegate = _propSetterCache[propertyInfo] = Expression.Lambda(setterCall, instanceExpression, argument).Compile();
                return (Action<T, object>) setterDelegate;
            }
        }
    }
}