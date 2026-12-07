using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.DontLeaveYet.Configuration;
using Jellyfin.Plugin.DontLeaveYet.Detection;
using Jellyfin.Plugin.DontLeaveYet.Sync;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Sync;

public class CollectionPlannerTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-00000000000c");

    [Fact]
    public void New_collection_gets_all_wanted_movies()
    {
        var changes = CollectionPlanner.Plan(
            new Dictionary<string, HashSet<Guid>> { ["Stay after the credits"] = [A, B] },
            new Dictionary<string, HashSet<Guid>>());

        var change = Assert.Single(changes);
        Assert.Equal("Stay after the credits", change.Name);
        Assert.Equal([A, B], change.Add);
        Assert.Empty(change.Remove);
    }

    [Fact]
    public void Existing_collection_gets_diff_only()
    {
        var changes = CollectionPlanner.Plan(
            new Dictionary<string, HashSet<Guid>> { ["Stay after the credits"] = [A, C] },
            new Dictionary<string, HashSet<Guid>> { ["Stay after the credits"] = [A, B] });

        var change = Assert.Single(changes);
        Assert.Equal([C], change.Add);
        Assert.Equal([B], change.Remove);
    }

    [Fact]
    public void Nothing_to_do_when_in_sync()
    {
        var changes = CollectionPlanner.Plan(
            new Dictionary<string, HashSet<Guid>> { ["Stay after the credits"] = [A] },
            new Dictionary<string, HashSet<Guid>> { ["Stay after the credits"] = [A] });

        Assert.Empty(changes);
    }

    [Fact]
    public void Unused_owned_collection_is_emptied()
    {
        // Switched from spoiler-safe to detailed: the old collection gets emptied.
        var changes = CollectionPlanner.Plan(
            new Dictionary<string, HashSet<Guid>> { ["Post-credits scene"] = [A] },
            new Dictionary<string, HashSet<Guid>> { ["Stay after the credits"] = [A, B] });

        Assert.Equal(2, changes.Count);
        Assert.Contains(changes, c => c.Name == "Post-credits scene" && c.Add.SequenceEqual([A]));
        Assert.Contains(changes, c => c.Name == "Stay after the credits" && c.Remove.Count == 2 && c.Add.Count == 0);
    }

    [Fact]
    public void Active_labels_follow_spoiler_mode()
    {
        Assert.Equal(["Stay after the credits"], LabelPlanner.ActiveLabels(new PluginConfiguration { SpoilerSafe = true }));
        Assert.Equal(
            ["Mid-credits scene", "Post-credits scene"],
            LabelPlanner.ActiveLabels(new PluginConfiguration { SpoilerSafe = false }));
    }
}
