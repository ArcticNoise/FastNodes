using System;
using System.Reflection;

namespace FastNodes.LoadProbe
{
    /// <summary>
    /// Late-bound access to editor members, so one probe source builds against commits that predate an API and reports
    /// <see cref="UnsupportedException"/> instead of failing to compile.
    /// </summary>
    internal static class Reflect
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static object? Call(object target, string method, params object?[] args)
        {
            var m = target.GetType().GetMethod(method, Any) ?? throw new UnsupportedException($"{target.GetType().Name}.{method}");
            return m.Invoke(target, args);
        }

        public static object Field(object target, string field)
        {
            var f = target.GetType().GetField(field, Any) ?? throw new UnsupportedException($"{target.GetType().Name}.{field}");
            return f.GetValue(target) ?? throw new UnsupportedException($"{target.GetType().Name}.{field} is null");
        }

        public static void Set(object target, string property, object value)
        {
            var p = target.GetType().GetProperty(property, Any) ?? throw new UnsupportedException($"{target.GetType().Name}.{property}");
            p.SetValue(target, value);
        }

        /// <summary>Sets an enum property by member name, e.g. <c>GridStyle = Lines</c>.</summary>
        public static void SetEnum(object target, string property, string member)
        {
            var p = target.GetType().GetProperty(property, Any) ?? throw new UnsupportedException($"{target.GetType().Name}.{property}");
            if (!Enum.TryParse(p.PropertyType, member, out var value))
            {
                throw new UnsupportedException($"{p.PropertyType.Name}.{member}");
            }
            p.SetValue(target, value);
        }
    }
}
