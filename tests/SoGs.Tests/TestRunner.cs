using System.Reflection;

namespace SoGs.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class FactAttribute : Attribute { }

public static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition) throw new AssertionException(message ?? "Expected true, got false.");
    }

    public static void False(bool condition, string? message = null)
    {
        if (condition) throw new AssertionException(message ?? "Expected false, got true.");
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new AssertionException(message ?? $"Expected <{expected}>, got <{actual}>.");
    }

    public static void NotEqual<T>(T notExpected, T actual, string? message = null)
    {
        if (EqualityComparer<T>.Default.Equals(notExpected, actual))
            throw new AssertionException(message ?? $"Did not expect <{notExpected}>.");
    }

    public static void Null(object? value, string? message = null)
    {
        if (value is not null) throw new AssertionException(message ?? $"Expected null, got <{value}>.");
    }

    public static void NotNull(object? value, string? message = null)
    {
        if (value is null) throw new AssertionException(message ?? "Expected non-null value.");
    }

    public static void InRange(double actual, double min, double max, string? message = null)
    {
        if (actual < min || actual > max)
            throw new AssertionException(message ?? $"Expected {actual} in [{min}, {max}].");
    }

    public static void Contains(string expectedSubstring, string actual, StringComparison comparison = StringComparison.Ordinal)
    {
        if (!actual.Contains(expectedSubstring, comparison))
            throw new AssertionException($"Expected \"{actual}\" to contain \"{expectedSubstring}\".");
    }

    public static void DoesNotContain(string forbiddenSubstring, string actual, StringComparison comparison = StringComparison.Ordinal)
    {
        if (actual.Contains(forbiddenSubstring, comparison))
            throw new AssertionException($"Expected \"{actual}\" NOT to contain \"{forbiddenSubstring}\".");
    }
}

public sealed class AssertionException : Exception
{
    public AssertionException(string message) : base(message) { }
}

public static class SmokeTests
{
    [Fact]
    public static void TestHarness_SmokeCheck_Runs()
    {
        Assert.Equal(4, 2 + 2);
    }
}

internal static class TestRunner
{
    [STAThread]
    private static int Main(string[] args)
    {
        string? filter = null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--filter") filter = args[i + 1];
        }

        var methods = Assembly.GetExecutingAssembly()
            .GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<FactAttribute>() is not null)
            .OrderBy(m => m.DeclaringType?.FullName)
            .ThenBy(m => m.Name)
            .ToList();

        if (!string.IsNullOrWhiteSpace(filter))
        {
            methods = methods
                .Where(m => $"{m.DeclaringType?.Name}.{m.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        int passed = 0, failed = 0;
        foreach (var method in methods)
        {
            string fullName = $"{method.DeclaringType?.Name}.{method.Name}";
            try
            {
                var result = method.Invoke(null, null);
                if (result is Task t) t.GetAwaiter().GetResult();
                Console.WriteLine($"  PASS  {fullName}");
                passed++;
            }
            catch (TargetInvocationException tie)
            {
                var ex = tie.InnerException ?? tie;
                Console.Error.WriteLine($"  FAIL  {fullName}: {ex.Message}");
                failed++;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"  FAIL  {fullName}: {ex.Message}");
                failed++;
            }
        }

        Console.WriteLine($"Total: {passed + failed}, Passed: {passed}, Failed: {failed}");
        return failed == 0 && passed > 0 ? 0 : 1;
    }
}
