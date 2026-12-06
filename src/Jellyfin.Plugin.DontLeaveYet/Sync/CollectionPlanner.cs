using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.DontLeaveYet.Sync;

/// <summary>
/// One collection's membership change.
/// </summary>
/// <param name="Name">Collection name (the label).</param>
/// <param name="Add">Movies to add.</param>
/// <param name="Remove">Movies to remove.</param>
public sealed record CollectionChange(string Name, IReadOnlyList<Guid> Add, IReadOnlyList<Guid> Remove);

/// <summary>
/// Works out how to bring the plugin's collections in line with the flagged movies.
/// </summary>
public static class CollectionPlanner
{
    /// <summary>
    /// Plans collection changes.
    /// </summary>
    /// <param name="wanted">For each label in use, the movies that should be in its collection.</param>
    /// <param name="existing">Current members of existing collections named after owned labels.</param>
    /// <returns>Changes for collections that need any; labels not in <paramref name="wanted"/> are emptied.</returns>
    public static IReadOnlyList<CollectionChange> Plan(
        IReadOnlyDictionary<string, HashSet<Guid>> wanted,
        IReadOnlyDictionary<string, HashSet<Guid>> existing)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        ArgumentNullException.ThrowIfNull(existing);

        var changes = new List<CollectionChange>();

        foreach (var (name, want) in wanted)
        {
            var have = existing.TryGetValue(name, out var members) ? members : [];
            var add = want.Where(id => !have.Contains(id)).OrderBy(id => id).ToList();
            var remove = have.Where(id => !want.Contains(id)).OrderBy(id => id).ToList();
            if (add.Count > 0 || remove.Count > 0)
            {
                changes.Add(new CollectionChange(name, add, remove));
            }
        }

        foreach (var (name, have) in existing)
        {
            if (!wanted.ContainsKey(name) && have.Count > 0)
            {
                changes.Add(new CollectionChange(name, [], have.OrderBy(id => id).ToList()));
            }
        }

        return changes;
    }
}
