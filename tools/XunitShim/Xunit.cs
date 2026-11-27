using System.Collections;
using System.Diagnostics;
using System.Reflection;

namespace Xunit
{
    [AttributeUsage(AttributeTargets.Method)]
    public class FactAttribute : Attribute
    {
        public string? Skip { get; set; }

        public string? DisplayName { get; set; }
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TheoryAttribute : FactAttribute
    {
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class InlineDataAttribute(params object?[] data) : Attribute
    {
        public object?[] Data { get; } = data;
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
    public sealed class CollectionAttribute(string name) : Attribute
    {
        public string Name { get; } = name;
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class MemberDataAttribute(string memberName) : Attribute
    {
        public string MemberName { get; } = memberName;
    }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
    public sealed class TraitAttribute(string name, string value) : Attribute
    {
        public string Name { get; } = name;

        public string Value { get; } = value;
    }

    public class XunitException(string message) : Exception(message);

    public static class Assert
    {
        public static void True(bool condition, string? userMessage = null)
        {
            if (!condition) throw new XunitException(userMessage ?? "Assert.True() failure");
        }

        public static void False(bool condition, string? userMessage = null)
        {
            if (condition) throw new XunitException(userMessage ?? "Assert.False() failure");
        }

        public static void Equal<T>(T expected, T actual)
        {
            if (expected is IEnumerable e && actual is IEnumerable a && expected is not string)
            {
                var el = e.Cast<object?>().ToList();
                var al = a.Cast<object?>().ToList();
                if (el.Count != al.Count || !el.Zip(al).All(p => Equals(p.First, p.Second)))
                    throw new XunitException($"Assert.Equal() failure: sequences differ\nExpected: [{string.Join(", ", el)}]\nActual:   [{string.Join(", ", al)}]");
                return;
            }

            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new XunitException($"Assert.Equal() failure\nExpected: {expected}\nActual:   {actual}");
        }

        public static void Equal(double expected, double actual, double tolerance)
        {
            if (Math.Abs(expected - actual) > tolerance)
                throw new XunitException($"Assert.Equal() failure: {actual} not within {tolerance} of {expected}");
        }

        public static void NotEqual<T>(T expected, T actual)
        {
            if (EqualityComparer<T>.Default.Equals(expected, actual))
                throw new XunitException($"Assert.NotEqual() failure: {actual}");
        }

        public static void Null(object? value)
        {
            if (value is not null) throw new XunitException($"Assert.Null() failure: {value}");
        }

        public static void NotNull(object? value)
        {
            if (value is null) throw new XunitException("Assert.NotNull() failure");
        }

        public static void Same(object? expected, object? actual)
        {
            if (!ReferenceEquals(expected, actual)) throw new XunitException("Assert.Same() failure");
        }

        public static void Empty(IEnumerable collection)
        {
            var items = collection.Cast<object?>().ToList();
            if (items.Count != 0) throw new XunitException($"Assert.Empty() failure: [{string.Join(", ", items)}]");
        }

        public static void NotEmpty(IEnumerable collection)
        {
            if (!collection.Cast<object?>().Any()) throw new XunitException("Assert.NotEmpty() failure");
        }

        public static T Single<T>(IEnumerable<T> collection)
        {
            var l = collection.ToList();
            if (l.Count != 1) throw new XunitException($"Assert.Single() failure: {l.Count} items");
            return l[0];
        }

        public static void Contains<T>(T expected, IEnumerable<T> collection)
        {
            if (!collection.Contains(expected)) throw new XunitException($"Assert.Contains() failure: {expected} not found");
        }

        public static void Contains<T>(IEnumerable<T> collection, Predicate<T> filter)
        {
            if (!collection.Any(x => filter(x))) throw new XunitException("Assert.Contains() failure: no match");
        }

        public static void Contains(string expectedSubstring, string? actual)
        {
            if (actual is null || !actual.Contains(expectedSubstring, StringComparison.Ordinal))
                throw new XunitException($"Assert.Contains() failure: '{expectedSubstring}' not in '{actual}'");
        }

        public static void DoesNotContain<T>(T expected, IEnumerable<T> collection)
        {
            if (collection.Contains(expected)) throw new XunitException($"Assert.DoesNotContain() failure: {expected}");
        }

        public static void DoesNotContain<T>(IEnumerable<T> collection, Predicate<T> filter)
        {
            if (collection.Any(x => filter(x))) throw new XunitException("Assert.DoesNotContain() failure");
        }

        public static void DoesNotContain(string expectedSubstring, string? actual)
        {
            if (actual is not null && actual.Contains(expectedSubstring, StringComparison.Ordinal))
                throw new XunitException($"Assert.DoesNotContain() failure: '{expectedSubstring}' found");
        }

        public static void All<T>(IEnumerable<T> collection, Action<T> action)
        {
            foreach (var x in collection) action(x);
        }

        public static void InRange<T>(T actual, T low, T high)
            where T : IComparable
        {
            if (actual.CompareTo(low) < 0 || actual.CompareTo(high) > 0)
                throw new XunitException($"Assert.InRange() failure: {actual} not in [{low}, {high}]");
        }

        public static T IsType<T>(object? value)
        {
            if (value is null || value.GetType() != typeof(T))
                throw new XunitException($"Assert.IsType() failure: expected {typeof(T)}, got {value?.GetType()}");
            return (T)value;
        }

        public static T Throws<T>(Action action)
            where T : Exception
        {
            try
            {
                action();
            }
            catch (T ex) when (ex.GetType() == typeof(T))
            {
                return ex;
            }
            catch (Exception ex)
            {
                throw new XunitException($"Assert.Throws() failure: expected {typeof(T)}, got {ex.GetType()}: {ex.Message}");
            }

            throw new XunitException($"Assert.Throws() failure: no exception, expected {typeof(T)}");
        }

        public static void Fail(string message) => throw new XunitException(message);
    }
}

namespace Xunit.Shim
{
    /// <summary>Reflection test runner. Args: optional substring filters on "Class.Method".</summary>
    public static class Runner
    {
        public static int Run(Assembly assembly, string[] args)
        {
            int passed = 0, failed = 0, skipped = 0;
            var sw = Stopwatch.StartNew();
            var tests = assembly.GetTypes()
                .Where(t => t.IsClass && t.IsPublic && !t.IsAbstract)
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance).Select(m => (t, m)))
                .Where(x => x.m.GetCustomAttribute<FactAttribute>() is not null)
                .OrderBy(x => x.t.FullName, StringComparer.Ordinal).ThenBy(x => x.m.Name, StringComparer.Ordinal);
            foreach (var (type, method) in tests)
            {
                var name = $"{type.Name}.{method.Name}";
                if (args.Length > 0 && !args.Any(a => name.Contains(a, StringComparison.OrdinalIgnoreCase))) continue;
                var fact = method.GetCustomAttribute<FactAttribute>()!;
                if (fact.Skip is not null)
                {
                    skipped++;
                    Console.WriteLine($"  SKIP {name}: {fact.Skip}");
                    continue;
                }

                var rows = new List<object?[]>();
                foreach (var d in method.GetCustomAttributes<InlineDataAttribute>()) rows.Add(d.Data);
                foreach (var md in method.GetCustomAttributes<MemberDataAttribute>())
                {
                    var member = type.GetProperty(md.MemberName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                        ?? type.GetMethod(md.MemberName, BindingFlags.Public | BindingFlags.Static)?.Invoke(null, null);
                    if (member is IEnumerable<object?[]> e) rows.AddRange(e);
                }

                if (rows.Count == 0) rows.Add([]);
                foreach (var row in rows)
                {
                    var label = row.Length == 0 ? name : $"{name}({string.Join(", ", row)})";
                    try
                    {
                        var instance = Activator.CreateInstance(type);
                        try
                        {
                            var result = method.Invoke(instance, ConvertArgs(method, row));
                            if (result is Task task) task.GetAwaiter().GetResult();
                        }
                        finally
                        {
                            (instance as IDisposable)?.Dispose();
                        }

                        passed++;
                    }
                    catch (Exception ex)
                    {
                        var inner = ex is TargetInvocationException { InnerException: { } ie } ? ie : ex;
                        failed++;
                        Console.WriteLine($"  FAIL {label}\n       {inner.GetType().Name}: {inner.Message.Replace("\n", "\n       ", StringComparison.Ordinal)}");
                        if (inner is not XunitException) Console.WriteLine(inner.StackTrace);
                    }
                }
            }

            Console.WriteLine($"Passed: {passed}, Failed: {failed}, Skipped: {skipped}  ({sw.Elapsed.TotalSeconds:F1}s)");
            return failed == 0 ? 0 : 1;
        }

        private static object?[] ConvertArgs(MethodInfo m, object?[] row)
        {
            var ps = m.GetParameters();
            var result = new object?[ps.Length];
            for (var i = 0; i < ps.Length; i++)
            {
                var v = i < row.Length ? row[i] : null;
                var pt = ps[i].ParameterType;
                result[i] = v is null || pt.IsInstanceOfType(v) ? v
                    : pt.IsEnum ? Enum.ToObject(pt, v)
                    : Convert.ChangeType(v, pt, System.Globalization.CultureInfo.InvariantCulture);
            }

            return result;
        }
    }
}
