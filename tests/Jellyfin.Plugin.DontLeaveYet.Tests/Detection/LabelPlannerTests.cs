using Jellyfin.Plugin.DontLeaveYet.Configuration;
using Jellyfin.Plugin.DontLeaveYet.Detection;

namespace Jellyfin.Plugin.DontLeaveYet.Tests.Detection;

public class LabelPlannerTests
{
    private static readonly PluginConfiguration SpoilerSafe = new() { SpoilerSafe = true };
    private static readonly PluginConfiguration Detailed = new() { SpoilerSafe = false };

    [Fact]
    public void Spoiler_safe_shows_one_label_for_any_combination()
    {
        Assert.Equal(["Stay after the credits"], LabelPlanner.LabelsFor(new CreditsScenes(true, false), SpoilerSafe));
        Assert.Equal(["Stay after the credits"], LabelPlanner.LabelsFor(new CreditsScenes(false, true), SpoilerSafe));
        Assert.Equal(["Stay after the credits"], LabelPlanner.LabelsFor(new CreditsScenes(true, true), SpoilerSafe));
    }

    [Fact]
    public void Detailed_mode_shows_mid_and_post_separately()
    {
        Assert.Equal(["Mid-credits scene", "Post-credits scene"], LabelPlanner.LabelsFor(new CreditsScenes(true, true), Detailed));
        Assert.Equal(["Post-credits scene"], LabelPlanner.LabelsFor(new CreditsScenes(false, true), Detailed));
    }

    [Fact]
    public void No_scene_means_no_labels()
    {
        Assert.Empty(LabelPlanner.LabelsFor(CreditsScenes.None, SpoilerSafe));
        Assert.Empty(LabelPlanner.LabelsFor(CreditsScenes.None, Detailed));
    }

    [Fact]
    public void PlanTags_adds_label_and_keeps_other_tags()
    {
        var owned = LabelPlanner.OwnedLabels(SpoilerSafe);
        var result = LabelPlanner.PlanTags(["superhero", "aftercreditsstinger"], ["Stay after the credits"], owned);

        Assert.Equal(["superhero", "aftercreditsstinger", "Stay after the credits"], result!);
    }

    [Fact]
    public void PlanTags_returns_null_when_nothing_changes()
    {
        var owned = LabelPlanner.OwnedLabels(SpoilerSafe);
        Assert.Null(LabelPlanner.PlanTags(["superhero", "Stay after the credits"], ["Stay after the credits"], owned));
        Assert.Null(LabelPlanner.PlanTags(["superhero"], [], owned));
    }

    [Fact]
    public void PlanTags_swaps_labels_when_switching_out_of_spoiler_safe()
    {
        var owned = LabelPlanner.OwnedLabels(Detailed);
        var result = LabelPlanner.PlanTags(
            ["Stay after the credits", "superhero"],
            ["Mid-credits scene", "Post-credits scene"],
            owned);

        Assert.Equal(["superhero", "Mid-credits scene", "Post-credits scene"], result!);
    }

    [Fact]
    public void PlanTags_removes_renamed_labels_via_previous_labels()
    {
        var config = new PluginConfiguration { SpoilerSafe = true, SpoilerSafeLabel = "Don't leave yet" };
        var owned = LabelPlanner.OwnedLabels(config, ["Stay after the credits"]);
        var result = LabelPlanner.PlanTags(["Stay after the credits"], ["Don't leave yet"], owned);

        Assert.Equal(["Don't leave yet"], result!);
    }

    [Fact]
    public void PlanTags_removes_label_when_flag_disappears()
    {
        var owned = LabelPlanner.OwnedLabels(SpoilerSafe);
        Assert.Equal(["drama"], LabelPlanner.PlanTags(["drama", "stay after the credits"], [], owned)!);
    }
}
