using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reporters;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Reporters;

[TestClass]
public class ReporterFactoryTests
{
    private static readonly Guid CityId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid HouseholdId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid ChildId = Guid.Parse("33333333-3333-4333-8333-333333333333");

    [TestMethod]
    public void CreateScoutElf_ForCityAndNumber_ReturnsElfIdWithoutChild()
    {
        // Arrange
        // Act
        var reporter = ReporterFactory.CreateScoutElf(CityId, 10);

        // Assert
        reporter.ShouldBe(new Reporter { Type = ReporterType.ScoutElf, Id = $"ELF-{CityId}-10" });
    }

    [TestMethod]
    public void CreateTeacher_ForCityAndNumber_ReturnsTeacherIdWithoutChild()
    {
        // Arrange
        // Act
        var reporter = ReporterFactory.CreateTeacher(CityId, 40);

        // Assert
        reporter.ShouldBe(new Reporter { Type = ReporterType.Teacher, Id = $"TCH-{CityId}-40" });
    }

    [TestMethod]
    public void CreateParent_ForHouseholdAndNumber_ReturnsParentIdWithoutChild()
    {
        // Arrange
        // Act
        var reporter = ReporterFactory.CreateParent(HouseholdId, 2);

        // Assert
        reporter.ShouldBe(new Reporter { Type = ReporterType.Parent, Id = $"PAR-{HouseholdId}-2" });
    }

    [TestMethod]
    public void CreateGrandparent_ForHouseholdAndNumber_ReturnsGrandparentIdWithoutChild()
    {
        // Arrange
        // Act
        var reporter = ReporterFactory.CreateGrandparent(HouseholdId, 4);

        // Assert
        reporter.ShouldBe(new Reporter { Type = ReporterType.Grandparent, Id = $"GPA-{HouseholdId}-4" });
    }

    [TestMethod]
    public void CreateSibling_ForReporterChild_ReturnsSiblingIdWithChild()
    {
        // Arrange
        // Act
        var reporter = ReporterFactory.CreateSibling(ChildId);

        // Assert
        reporter.ShouldBe(new Reporter { Type = ReporterType.Sibling, Id = $"SIB-{ChildId}", ChildId = ChildId });
    }

    [TestMethod]
    public void CreateSelf_ForChild_ReturnsSelfIdWithChild()
    {
        // Arrange
        // Act
        var reporter = ReporterFactory.CreateSelf(ChildId);

        // Assert
        reporter.ShouldBe(new Reporter { Type = ReporterType.Self, Id = $"SELF-{ChildId}", ChildId = ChildId });
    }

    [TestMethod]
    public void CreateParent_ForAnyReporter_UsesLowercaseHyphenatedGuid()
    {
        // Arrange
        var householdId = Guid.Parse("ABCDEF00-0000-4000-8000-000000000001");

        // Act
        var reporter = ReporterFactory.CreateParent(householdId, 1);

        // Assert
        reporter.Id.ShouldBe("PAR-abcdef00-0000-4000-8000-000000000001-1");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(11)]
    public void CreateScoutElf_WhenNumberIsOutsideOneToTen_ThrowsArgumentOutOfRangeException(int number)
    {
        // Arrange
        // Act
        var act = () => ReporterFactory.CreateScoutElf(CityId, number);

        // Assert
        Should.Throw<ArgumentOutOfRangeException>(act);
    }

    [TestMethod]
    public void CreateParent_WhenNumberIsThree_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        // Act
        var act = () => ReporterFactory.CreateParent(HouseholdId, 3);

        // Assert
        Should.Throw<ArgumentOutOfRangeException>(act);
    }
}
