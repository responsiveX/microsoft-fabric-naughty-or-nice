using NorthPole.Hotline.Children;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Testing.Unit.MsTest.TestData;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Children;

[TestClass]
public class ChildPoolTests
{
    [TestMethod]
    public void Constructor_WhenFeaturedHouseholdsArePresent_LeavesThemOut()
    {
        // Arrange
        var others = ChildPools.CreateChildren(householdCount: 3, childrenPerHousehold: 1);
        var tilly = new RegistryChild(FeaturedChildren.TillyId, Guid.Parse("00000000-0000-4000-8000-100000000002"), Guid.NewGuid());
        var timmy = new RegistryChild(FeaturedChildren.LittleTimmyId, FeaturedChildren.LittleTimmyHouseholdId, Guid.NewGuid());

        // Act
        var pool = new ChildPool([.. others, tilly, timmy]);

        // Assert
        pool.Count.ShouldBe(3);
    }

    [TestMethod]
    public void PickSibling_WhenChildIsOnlyChild_ReturnsNull()
    {
        // Arrange
        var children = ChildPools.CreateChildren(householdCount: 5, childrenPerHousehold: 1);
        var pool = new ChildPool(children);

        // Act
        var sibling = pool.PickSibling(children[0], new Random(1));

        // Assert
        sibling.ShouldBeNull();
    }

    [TestMethod]
    public void PickSibling_WhenHouseholdHasSiblings_ReturnsOtherChildFromSameHousehold()
    {
        // Arrange
        var children = ChildPools.CreateChildren(householdCount: 2, childrenPerHousehold: 3);
        var pool = new ChildPool(children);
        var child = children[0];
        var random = new Random(1);

        // Act
        var siblings = Enumerable.Range(0, 200).Select(_ => pool.PickSibling(child, random)).ToArray();

        // Assert
        siblings.ShouldAllBe(sibling => sibling != null && sibling.HouseholdId == child.HouseholdId && sibling.Id != child.Id);
        siblings.Select(sibling => sibling!.Id).Distinct().Count().ShouldBe(2);
    }

    [TestMethod]
    public void PickChildFromAnotherHousehold_WhenPoolHasOtherHouseholds_ReturnsChildFromDifferentHousehold()
    {
        // Arrange
        var children = ChildPools.CreateChildren(householdCount: 10, childrenPerHousehold: 2);
        var pool = new ChildPool(children);
        var child = children[0];
        var random = new Random(1);

        // Act
        var others = Enumerable.Range(0, 200).Select(_ => pool.PickChildFromAnotherHousehold(child, random)).ToArray();

        // Assert
        others.ShouldAllBe(other => other != null && other.HouseholdId != child.HouseholdId);
    }

    [TestMethod]
    public void PickChild_WhenPoolIsEmpty_ThrowsInvalidOperationException()
    {
        // Arrange
        var pool = ChildPool.Empty;

        // Act
        var act = () => pool.PickChild(new Random(1));

        // Assert
        Should.Throw<InvalidOperationException>(act);
    }
}
