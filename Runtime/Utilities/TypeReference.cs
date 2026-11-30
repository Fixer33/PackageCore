using System;
using UnityEngine;

namespace Core.Utilities
{
    [Serializable]
    public abstract class TypeReference
    {
        /// <summary>What the inspector stores when no type is picked.</summary>
        protected const string NO_TYPE = "No type";

#if UNITY_EDITOR
        public virtual Type Editor_GetTypeBase() => null;
#endif
    }

    /// <summary>A serializable reference to a type assignable to <typeparamref name="T"/>, picked from a dropdown in
    /// the inspector. Stores the type's full name.</summary>
    [Serializable]
    public class TypeReference<T> : TypeReference
    {
        [SerializeField] private string _typeName;
        private Type _type;
        private bool _noTypeFound;

        public TypeReference()
        {
        }

        public TypeReference(Type type)
        {
            if (type != null && typeof(T).IsAssignableFrom(type) == false)
                throw new ArgumentException($"{type.FullName} is not assignable to {typeof(T).FullName}.", nameof(type));

            _typeName = type?.FullName;
            _type = type;
        }

        /// <summary>True when a type is picked (it may still fail to resolve if it was renamed).</summary>
        public bool IsSet => string.IsNullOrEmpty(_typeName) == false && _typeName != NO_TYPE;

#if UNITY_EDITOR
        public override Type Editor_GetTypeBase() => typeof(T);
#endif

        /// <summary>The referenced type, or null when none is set or it can't be found.</summary>
        public Type Get()
        {
            if (_type != null || _noTypeFound)
                return _type;

            if (IsSet == false)
                return null;

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly == null)
                    continue;

                _type = assembly.GetType(_typeName);
                if (_type != null)
                    return _type;
            }

            _noTypeFound = true;
            return null;
        }

        public override string ToString() => IsSet ? _typeName : NO_TYPE;
    }
}
