using System.Reflection;
using Xunit;

namespace LiveCaptionTranslator.Tests;

/// <summary>
/// Small in-process runner. The regular VSTest host cannot open a handle to its parent
/// process in this environment, so the same xUnit facts are invoked by reflection here.
/// Run with: dotnet run --project tests/LiveCaptionTranslator.Tests
/// </summary>
internal static class Program
{
    private static async Task<int> Main()
    {
        var passed = 0;
        var failed = 0;

        var testTypes = typeof(Program).Assembly
            .GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract)
            .OrderBy(type => type.FullName, StringComparer.Ordinal);

        foreach (var type in testTypes)
        {
            var tests = type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Where(method => method.GetCustomAttribute<FactAttribute>() is not null)
                .OrderBy(method => method.Name, StringComparer.Ordinal)
                .ToList();
            if (tests.Count == 0)
            {
                continue;
            }

            foreach (var test in tests)
            {
                var displayName = type.Name + "." + test.Name;
                try
                {
                    var instance = Activator.CreateInstance(type);
                    var returned = test.Invoke(instance, null);
                    if (returned is Task task)
                    {
                        await task;
                    }

                    passed++;
                    Console.WriteLine("PASS  " + displayName);
                }
                catch (TargetInvocationException ex)
                {
                    failed++;
                    Console.WriteLine("FAIL  " + displayName);
                    Console.WriteLine(ex.InnerException ?? ex);
                }
                catch (Exception ex)
                {
                    failed++;
                    Console.WriteLine("FAIL  " + displayName);
                    Console.WriteLine(ex);
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine("Result: {0} passed, {1} failed.", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
