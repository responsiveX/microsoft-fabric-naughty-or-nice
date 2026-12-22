using NorthPole.Hotline.Testing.Unit.MsTest.TestData;
using NorthPole.Hotline.Workshop;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Workshop;

[TestClass]
public class WorkshopRecordSetTests
{
    [TestMethod]
    public void GetPage_ForFirstPage_ReturnsItsRecordsInFileOrderWithNextPage()
    {
        // Arrange
        var subject = new WorkshopRecordSet(WorkshopRecords.CreateCountry("AU", 3, 3, 2));

        // Act
        var page = subject.GetPage("AU", 1);

        // Assert
        page.Records.Select(record => record.ReportId).ShouldBe(["AU-1-1", "AU-1-2", "AU-1-3"]);
        page.Page.ShouldBe(1);
        page.PageSize.ShouldBe(3);
        page.TotalPages.ShouldBe(3);
        page.TotalRecords.ShouldBe(8);
        page.HasNextPage.ShouldBeTrue();
    }

    [TestMethod]
    public void GetPage_ForLastPage_ReturnsShortPageWithNoNextPage()
    {
        // Arrange
        var subject = new WorkshopRecordSet(WorkshopRecords.CreateCountry("AU", 3, 3, 2));

        // Act
        var page = subject.GetPage("AU", 3);

        // Assert
        page.Records.Select(record => record.ReportId).ShouldBe(["AU-3-1", "AU-3-2"]);
        page.PageSize.ShouldBe(3);
        page.HasNextPage.ShouldBeFalse();
    }

    [TestMethod]
    public void GetPage_WhenPageIsPastLastPage_ReturnsNoRecordsAndNoNextPage()
    {
        // Arrange
        var subject = new WorkshopRecordSet(WorkshopRecords.CreateCountry("AU", 3, 2));

        // Act
        var page = subject.GetPage("AU", 3);

        // Assert
        page.Records.ShouldBeEmpty();
        page.TotalPages.ShouldBe(2);
        page.TotalRecords.ShouldBe(5);
        page.HasNextPage.ShouldBeFalse();
    }

    [TestMethod]
    public void GetPage_WhenCountryHasNoRecords_ReturnsZeroPages()
    {
        // Arrange
        var subject = new WorkshopRecordSet(WorkshopRecords.CreateCountry("AU", 3));

        // Act
        var page = subject.GetPage("NZ", 1);

        // Assert
        page.CountryCode.ShouldBe("NZ");
        page.Records.ShouldBeEmpty();
        page.PageSize.ShouldBe(0);
        page.TotalPages.ShouldBe(0);
        page.TotalRecords.ShouldBe(0);
        page.HasNextPage.ShouldBeFalse();
    }

    [TestMethod]
    public void GetPage_WhenCountryCodeCaseDiffers_ReturnsCountryAsRecordsSpellIt()
    {
        // Arrange
        var subject = new WorkshopRecordSet(WorkshopRecords.CreateCountry("AU", 2));

        // Act
        var page = subject.GetPage("au", 1);

        // Assert
        page.CountryCode.ShouldBe("AU");
        page.Records.Count.ShouldBe(2);
    }

    [TestMethod]
    public void GetPage_WhenCountriesAreInterleaved_CountsPagesWithinEachCountry()
    {
        // Arrange
        var records = new[]
        {
            WorkshopRecords.Create("AU", 1, 1),
            WorkshopRecords.Create("NZ", 1, 1),
            WorkshopRecords.Create("AU", 2, 1),
            WorkshopRecords.Create("NZ", 1, 2),
        };
        var subject = new WorkshopRecordSet(records);

        // Act
        var page = subject.GetPage("NZ", 1);

        // Assert
        page.Records.Select(record => record.ReportId).ShouldBe(["NZ-1-1", "NZ-1-2"]);
        page.TotalPages.ShouldBe(1);
        subject.GetPage("AU", 1).TotalPages.ShouldBe(2);
    }

    [TestMethod]
    public void GetPage_WhenPageIsLessThanOne_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var subject = new WorkshopRecordSet(WorkshopRecords.CreateCountry("AU", 2));

        // Act
        var act = () => subject.GetPage("AU", 0);

        // Assert
        Should.Throw<ArgumentOutOfRangeException>(act);
    }

    [TestMethod]
    public void Constructor_WithSeveralCountries_CountsEveryRecordAndListsCountries()
    {
        // Arrange
        var records = WorkshopRecords.CreateCountry("NZ", 2).Concat(WorkshopRecords.CreateCountry("AU", 3, 1));

        // Act
        var subject = new WorkshopRecordSet(records);

        // Assert
        subject.Count.ShouldBe(6);
        subject.CountryCodes.ShouldBe(["AU", "NZ"]);
    }

    [TestMethod]
    [DataRow(2, DisplayName = "First page is not 1")]
    [DataRow(0, DisplayName = "Page 0")]
    public void Constructor_WhenFirstPageIsNotOne_ThrowsInvalidDataException(int firstPage)
    {
        // Arrange
        var records = new[] { WorkshopRecords.Create("AU", firstPage, 1) };

        // Act
        var act = () => new WorkshopRecordSet(records);

        // Assert
        Should.Throw<InvalidDataException>(act).Message.ShouldContain("AU-");
    }

    [TestMethod]
    [DataRow(4, DisplayName = "Skips a page")]
    [DataRow(1, DisplayName = "Goes back a page")]
    public void Constructor_WhenPagesAreOutOfOrder_ThrowsInvalidDataException(int thirdRecordPage)
    {
        // Arrange
        var records = new[]
        {
            WorkshopRecords.Create("AU", 1, 1),
            WorkshopRecords.Create("AU", 2, 1),
            WorkshopRecords.Create("AU", thirdRecordPage, 2),
        };

        // Act
        var act = () => new WorkshopRecordSet(records);

        // Assert
        Should.Throw<InvalidDataException>(act).Message.ShouldContain("AU-");
    }

    [TestMethod]
    public void Constructor_WhenRecordHasNoCountryCode_ThrowsInvalidDataException()
    {
        // Arrange
        var records = new[] { WorkshopRecords.Create("AU", 1, 1) with { CountryCode = "" } };

        // Act
        var act = () => new WorkshopRecordSet(records);

        // Assert
        Should.Throw<InvalidDataException>(act);
    }

    [TestMethod]
    public void Empty_ForAnyCountry_HasNoRecords()
    {
        // Act
        var page = WorkshopRecordSet.Empty.GetPage("AU", 1);

        // Assert
        WorkshopRecordSet.Empty.Count.ShouldBe(0);
        page.TotalPages.ShouldBe(0);
    }
}
