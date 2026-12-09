#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace StarBreaker.Entities;

public partial class Entity
{
        public readonly List<object> _components = new();

        public T AddComponent<T>(T component) where T : class
        {
                ArgumentNullException.ThrowIfNull(component);
                if (HasExactComponent(component.GetType()))
                {
                        throw new InvalidOperationException($"Entity already contains component '{component.GetType().Name}'.");
                }

                _components.Add(component);
                return component;
        }

        public T SetComponent<T>(T component) where T : class
        {
                ArgumentNullException.ThrowIfNull(component);
                RemoveExactComponent(component.GetType());
                _components.Add(component);
                return component;
        }

        public bool TryGetComponent<T>([NotNullWhen(true)] out T? component) where T : class
        {
                for (int i = 0; i < _components.Count; ++i)
                {
                        if (_components[i] is T match)
                        {
                                component = match;
                                return true;
                        }
                }

                component = null;
                return false;
        }

        public T GetComponent<T>() where T : class
        {
                if (TryGetComponent(out T? component))
                {
                        return component;
                }

                throw new InvalidOperationException($"Component '{typeof(T).Name}' not found on entity.");
        }

        public bool HasComponent<T>() where T : class => TryGetComponent<T>(out _);

        public bool RemoveComponent<T>() where T : class
        {
                bool removed = false;
                for (int i = _components.Count - 1; i >= 0; --i)
                {
                        if (_components[i] is T)
                        {
                                _components.RemoveAt(i);
                                removed = true;
                        }
                }

                return removed;
        }

        public void ClearComponents()
        {
                _components.Clear();
        }

        public bool HasExactComponent(Type componentType)
        {
                for (int i = 0; i < _components.Count; ++i)
                {
                        if (_components[i].GetType() == componentType)
                        {
                                return true;
                        }
                }

                return false;
        }

        public void RemoveExactComponent(Type componentType)
        {
                for (int i = _components.Count - 1; i >= 0; --i)
                {
                        if (_components[i].GetType() == componentType)
                        {
                                _components.RemoveAt(i);
                        }
                }
        }
}
