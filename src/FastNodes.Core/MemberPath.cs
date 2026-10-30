using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;

namespace FastNodes.Core
{
    /// <summary>
    /// Reads a dotted property path ("Source", "Output.Socket") from any object.
    /// Each segment compiles to a delegate once per runtime type, so a read costs a dictionary lookup and a call.
    /// Consumers keep plain view models; no base class or interface is needed.
    /// </summary>
    public sealed class MemberPath
    {
        private readonly Segment[] _segments;

        public string Path { get; }

        public MemberPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path must not be empty.", nameof(path));
            Path = path;
            string[] names = path.Split('.');
            _segments = new Segment[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i].Trim();
                if (name.Length == 0) throw new ArgumentException($"Path '{path}' has an empty segment.", nameof(path));
                _segments[i] = new Segment(name);
            }
        }

        /// <summary>Returns the value at the path, or null when any step is null.</summary>
        /// <exception cref="InvalidOperationException">A segment names no readable public instance property.</exception>
        public object? GetValue(object? source)
        {
            object? current = source;
            for (int i = 0; i < _segments.Length && current != null; i++)
                current = _segments[i].Read(current);
            return current;
        }

        private sealed class Segment
        {
            private readonly string _name;
            private readonly Dictionary<Type, Func<object, object?>> _readers = new Dictionary<Type, Func<object, object?>>();
            private Type? _lastType;
            private Func<object, object?>? _lastReader;

            public Segment(string name) { _name = name; }

            public object? Read(object target)
            {
                Type type = target.GetType();
                if (type != _lastType)
                {
                    if (!_readers.TryGetValue(type, out var reader))
                    {
                        reader = Compile(type);
                        _readers[type] = reader;
                    }
                    _lastType = type;
                    _lastReader = reader;
                }
                return _lastReader!(target);
            }

            private Func<object, object?> Compile(Type type)
            {
                PropertyInfo? prop = type.GetProperty(_name, BindingFlags.Public | BindingFlags.Instance);
                if (prop == null || !prop.CanRead || prop.GetIndexParameters().Length != 0)
                    throw new InvalidOperationException($"Type '{type.FullName}' has no readable public property '{_name}'.");
                var p = Expression.Parameter(typeof(object), "o");
                var body = Expression.Convert(Expression.Property(Expression.Convert(p, type), prop), typeof(object));
                return Expression.Lambda<Func<object, object?>>(body, p).Compile();
            }
        }
    }
}
