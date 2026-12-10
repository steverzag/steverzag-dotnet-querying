using System.Reflection;

namespace Steverzag.PropertySelectors.Tests;

/// <summary>A policy that restricts the framework date and time types, Guid and decimal to a few members, and a date member read from another one.</summary>
internal static class DatePolicy
{
    private static readonly Dictionary<Type, HashSet<string>> Members = new()
    {
        [typeof(DateTime)] = ["Year", "Month", "Day", "Hour", "Minute", "Date", "DayOfYear"],
        [typeof(DateTimeOffset)] = [],
        [typeof(DateOnly)] = ["Year", "Month", "Day", "DayOfYear"],
        [typeof(TimeOnly)] = [],
        [typeof(TimeSpan)] = [],
        [typeof(Guid)] = [],
        [typeof(decimal)] = [],
    };

    public static SelectorPolicy Instance { get; } = SelectorPolicy.All.Only(context =>
        (!Members.TryGetValue(context.Type, out var names) || names.Contains(context.Property.Name))
        && !(context.SourceType is { } source && Members.ContainsKey(source) && Members.ContainsKey(context.Type)));
}
