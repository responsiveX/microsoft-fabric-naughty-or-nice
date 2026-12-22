using System.ComponentModel.DataAnnotations;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest;

[TestClass]
public class HotlineOptionsTests
{
    [TestMethod]
    public void CountryCode_WhenTwoUppercaseLetters_PassesValidation()
    {
        // Arrange
        var options = new HotlineOptions { CountryCode = "AU" };

        // Act
        var errors = Validate(options);

        // Assert
        errors.ShouldBeEmpty();
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("au")]
    [DataRow("AUS")]
    public void CountryCode_WhenNotTwoUppercaseLetters_FailsValidation(string countryCode)
    {
        // Arrange
        var options = new HotlineOptions { CountryCode = countryCode };

        // Act
        var errors = Validate(options);

        // Assert
        errors.ShouldContain(error => error.MemberNames.Contains(nameof(HotlineOptions.CountryCode)));
    }

    [TestMethod]
    [DataRow(-0.1)]
    [DataRow(1.1)]
    public void GoodDeedShare_WhenOutsideZeroToOne_FailsValidation(double share)
    {
        // Arrange
        var options = new HotlineOptions { CountryCode = "AU", GoodDeedShare = share };

        // Act
        var errors = Validate(options);

        // Assert
        errors.ShouldContain(error => error.MemberNames.Contains(nameof(HotlineOptions.GoodDeedShare)));
    }

    [TestMethod]
    [DataRow(-0.1)]
    [DataRow(1.1)]
    public void InvalidSiblingShare_WhenOutsideZeroToOne_FailsValidation(double share)
    {
        // Arrange
        var options = new HotlineOptions { CountryCode = "AU", InvalidSiblingShare = share };

        // Act
        var errors = Validate(options);

        // Assert
        errors.ShouldContain(error => error.MemberNames.Contains(nameof(HotlineOptions.InvalidSiblingShare)));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3_600_001)]
    public void MinDelayMilliseconds_WhenOutsideOneToOneHour_FailsValidation(int delay)
    {
        // Arrange
        var options = new HotlineOptions { CountryCode = "AU", MinDelayMilliseconds = delay };

        // Act
        var errors = Validate(options);

        // Assert
        errors.ShouldContain(error => error.MemberNames.Contains(nameof(HotlineOptions.MinDelayMilliseconds)));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3_600_001)]
    public void MaxDelayMilliseconds_WhenOutsideOneToOneHour_FailsValidation(int delay)
    {
        // Arrange
        var options = new HotlineOptions { CountryCode = "AU", MaxDelayMilliseconds = delay };

        // Act
        var errors = Validate(options);

        // Assert
        errors.ShouldContain(error => error.MemberNames.Contains(nameof(HotlineOptions.MaxDelayMilliseconds)));
    }

    private static List<ValidationResult> Validate(HotlineOptions options)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), errors, validateAllProperties: true);
        return errors;
    }
}
