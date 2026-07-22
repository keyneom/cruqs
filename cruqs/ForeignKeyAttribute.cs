using System;

namespace cruqs
{
    /// <summary>
    /// Marks a Guid property as an FK-like reference to another flat model.
    /// Used by <see cref="FkValidator"/> during create/attach validation spikes.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class ForeignKeyAttribute : Attribute
    {
        public Type ParentFlatModelType { get; }

        public ForeignKeyAttribute(Type parentFlatModelType)
        {
            ParentFlatModelType = parentFlatModelType ?? throw new ArgumentNullException(nameof(parentFlatModelType));
        }
    }
}
