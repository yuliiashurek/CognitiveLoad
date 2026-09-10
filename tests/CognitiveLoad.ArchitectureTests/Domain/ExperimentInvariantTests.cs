using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.ArchitectureTests.Domain;

public sealed class ExperimentInvariantTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Publish_requires_an_interface_with_a_task()
    {
        var experiment = Experiment.Create("Research", null, Now);

        Assert.Throws<DomainRuleViolationException>(() => experiment.Publish(Now.AddMinutes(1)));

        var experimentInterface = experiment.AddInterface(
            "Simple UI",
            null,
            "https://example.test/simple",
            "v1",
            1);

        Assert.Throws<DomainRuleViolationException>(() => experiment.Publish(Now.AddMinutes(1)));

        experiment.AddTask(
            experimentInterface.Id,
            "Find an item",
            "Find and select the requested item.",
            1,
            TaskCompletionMode.ManualConfirmation);

        experiment.Publish(Now.AddMinutes(1));

        Assert.Equal(ExperimentStatus.Published, experiment.Status);
    }

    [Fact]
    public void Published_definition_is_immutable()
    {
        var experiment = CreatePublishedExperiment();

        Assert.Throws<DomainRuleViolationException>(() =>
            experiment.UpdateDetails("Changed", null));
        Assert.Throws<DomainRuleViolationException>(() =>
            experiment.AddInterface(
                "Another UI",
                null,
                "https://example.test/other",
                "v1",
                2));
        var existing = experiment.Interfaces.Single();
        Assert.Throws<DomainRuleViolationException>(() => experiment.UpdateInterface(
            existing.Id,
            existing.Name,
            existing.Description,
            InterfaceDeliveryMode.Hosted,
            null,
            "cognitive-load-demo-v1",
            existing.VersionLabel,
            existing.DefaultPresentationOrder));
    }

    [Fact]
    public void Access_link_requires_a_published_experiment_and_sha256_hash()
    {
        var draft = Experiment.Create("Draft", null, Now);

        Assert.Throws<DomainRuleViolationException>(() =>
            draft.IssueAccessLink(new byte[32], Now));

        var published = CreatePublishedExperiment();
        Assert.Throws<DomainRuleViolationException>(() =>
            published.IssueAccessLink(new byte[31], Now.AddMinutes(2)));

        var link = published.IssueAccessLink(new byte[32], Now.AddMinutes(2));

        Assert.True(link.IsUsableAt(Now.AddMinutes(3)));
    }

    [Fact]
    public void Interface_default_orders_are_unique_inside_experiment()
    {
        var experiment = Experiment.Create("Research", null, Now);
        experiment.AddInterface(
            "First UI",
            null,
            "https://example.test/first",
            "v1",
            1);

        Assert.Throws<DomainRuleViolationException>(() =>
            experiment.AddInterface(
                "Second UI",
                null,
                "https://example.test/second",
                "v1",
                1));
    }

    [Fact]
    public void External_interface_requires_url_and_forbids_hosted_template()
    {
        var experiment = Experiment.Create("Research", null, Now);

        Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface(
            "Invalid", null, InterfaceDeliveryMode.External, null, null, "v1", 1));
        Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface(
            "Invalid", null, InterfaceDeliveryMode.External,
            "https://example.test", "cognitive-load-demo-v1", "v1", 1));
    }

    [Fact]
    public void Hosted_interface_requires_key_and_forbids_external_url()
    {
        var experiment = Experiment.Create("Research", null, Now);

        Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface(
            "Invalid", null, InterfaceDeliveryMode.Hosted, null, null, "v1", 1));
        Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface(
            "Invalid", null, InterfaceDeliveryMode.Hosted,
            "https://example.test", "cognitive-load-demo-v1", "v1", 1));

        var hosted = experiment.AddInterface(
            "Hosted", null, InterfaceDeliveryMode.Hosted,
            null, "cognitive-load-demo-v1", "v1", 1);

        Assert.Equal(InterfaceDeliveryMode.Hosted, hosted.DeliveryMode);
        Assert.Null(hosted.StartUrl);
        Assert.Equal("cognitive-load-demo-v1", hosted.HostedTemplateKey);
    }

    private static Experiment CreatePublishedExperiment()
    {
        var experiment = Experiment.Create("Research", null, Now);
        var experimentInterface = experiment.AddInterface(
            "Simple UI",
            null,
            "https://example.test/simple",
            "v1",
            1);
        experiment.AddTask(
            experimentInterface.Id,
            "Find an item",
            "Find and select the requested item.",
            1,
            TaskCompletionMode.ManualConfirmation);
        experiment.Publish(Now.AddMinutes(1));
        return experiment;
    }

    [Fact]
    public void Gaze_policy_defaults_to_disabled_and_is_immutable_after_publish()
    {
        var experiment = Experiment.Create("Research", null, Now);
        Assert.Equal(GazeTrackingPolicy.Disabled, experiment.GazeTrackingPolicy);
        experiment.SetGazeTrackingPolicy(GazeTrackingPolicy.Required);
        var definition = experiment.AddInterface("Hosted", null, InterfaceDeliveryMode.Hosted,
            null, "cognitive-load-demo-v1", "v1", 1);
        experiment.AddTask(definition.Id, "Task", "Do it", 1, TaskCompletionMode.ManualConfirmation);
        experiment.Publish(Now.AddMinutes(1));
        Assert.Throws<DomainRuleViolationException>(() =>
            experiment.SetGazeTrackingPolicy(GazeTrackingPolicy.Optional));
    }
}
