using System;

namespace cruqs
{
    /// <summary>
    /// Marks a FlatModel property so that when it appears in an Update command,
    /// a dedicated fact of the given type is emitted instead of (or in addition to)
    /// a generic Updated fact. FactType may be an open generic (e.g. typeof(Deleted<>)).
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class ProducesFactAttribute : Attribute
    {
        public Type FactType { get; }

        public ProducesFactAttribute(Type factType)
        {
            FactType = factType ?? throw new ArgumentNullException(nameof(factType));
        }
    }
}
