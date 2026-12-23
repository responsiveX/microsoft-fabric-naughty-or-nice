using NorthPole.Hotline.Behaviours;
using NorthPole.Hotline.Messaging.Abstractions;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Behaviours;

[TestClass]
public class BehaviourCatalogueTests
{
    [TestMethod]
    public void Get_ForEveryBehaviourCode_ReturnsDefinitionWithSeverityFromOneToFive()
    {
        // Arrange
        var codes = Enum.GetValues<BehaviourCode>();

        // Act
        var definitions = codes.Select(BehaviourCatalogue.Get).ToArray();

        // Assert
        definitions.Select(definition => definition.Code).ShouldBe(codes);
        definitions.ShouldAllBe(definition => definition.Severity >= 1 && definition.Severity <= 5);
    }

    [TestMethod]
    public void GoodDeeds_ForEveryBehaviour_IsGoodDeedReported()
    {
        // Arrange
        var behaviours = BehaviourCatalogue.GoodDeeds;

        // Act
        var eventTypes = behaviours.Select(behaviour => behaviour.EventType).Distinct();

        // Assert
        eventTypes.ShouldBe([BehaviourEventType.GoodDeedReported]);
    }

    [TestMethod]
    public void NaughtyDeedsAndSiblingSpreeDeeds_ForEveryBehaviour_IsNaughtyDeedReported()
    {
        // Arrange
        var behaviours = BehaviourCatalogue.NaughtyDeeds.Concat(BehaviourCatalogue.SiblingSpreeDeeds);

        // Act
        var eventTypes = behaviours.Select(behaviour => behaviour.EventType).Distinct();

        // Assert
        eventTypes.ShouldBe([BehaviourEventType.NaughtyDeedReported]);
    }
}
