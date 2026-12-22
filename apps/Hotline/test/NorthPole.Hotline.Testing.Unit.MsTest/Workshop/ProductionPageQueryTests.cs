using NorthPole.Hotline.Workshop;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Workshop;

[TestClass]
public class ProductionPageQueryTests
{
    [TestMethod]
    public void TryParse_WhenPageIsMissing_ReturnsPageOne()
    {
        // Act
        var parsed = ProductionPageQuery.TryParse("AU", null, out var query, out var errors);

        // Assert
        parsed.ShouldBeTrue();
        query.ShouldBe(new ProductionPageQuery("AU", 1));
        errors.ShouldBeEmpty();
    }

    [TestMethod]
    [DataRow("1", 1)]
    [DataRow("2", 2)]
    [DataRow("014", 14)]
    public void TryParse_WhenPageIsPositiveNumber_ReturnsThatPage(string page, int expected)
    {
        // Act
        var parsed = ProductionPageQuery.TryParse("AU", page, out var query, out _);

        // Assert
        parsed.ShouldBeTrue();
        query!.Page.ShouldBe(expected);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void TryParse_WhenCountryCodeIsMissing_ReturnsCountryCodeError(string? countryCode)
    {
        // Act
        var parsed = ProductionPageQuery.TryParse(countryCode, "1", out var query, out var errors);

        // Assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
        errors.Keys.ShouldBe(["countryCode"]);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("abc")]
    [DataRow("1.5")]
    [DataRow("")]
    [DataRow(" 2", DisplayName = "Leading space")]
    [DataRow("99999999999", DisplayName = "Too large for an int")]
    public void TryParse_WhenPageIsNotPositiveWholeNumber_ReturnsPageError(string page)
    {
        // Act
        var parsed = ProductionPageQuery.TryParse("AU", page, out var query, out var errors);

        // Assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
        errors.Keys.ShouldBe(["page"]);
    }

    [TestMethod]
    public void TryParse_WhenCountryCodeAndPageAreBothBad_ReturnsBothErrors()
    {
        // Act
        var parsed = ProductionPageQuery.TryParse(null, "0", out _, out var errors);

        // Assert
        parsed.ShouldBeFalse();
        errors.Keys.ShouldBe(["countryCode", "page"], ignoreOrder: true);
    }
}
