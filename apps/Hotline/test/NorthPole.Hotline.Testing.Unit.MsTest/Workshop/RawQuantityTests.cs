using NorthPole.Hotline.Workshop;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Workshop;

[TestClass]
public class RawQuantityTests
{
    [TestMethod]
    [DataRow("350", 350L)]
    [DataRow("0", 0L)]
    [DataRow("-40", -40L)]
    [DataRow("9223372036854775807", long.MaxValue)]
    public void From_WhenRawIsPlainInteger_ReturnsNumber(string raw, long expected)
    {
        // Act
        var quantity = RawQuantity.From(raw);

        // Assert
        quantity.Number.ShouldBe(expected);
        quantity.Text.ShouldBeNull();
        quantity.IsNull.ShouldBeFalse();
    }

    [TestMethod]
    [DataRow("1200 gifts")]
    [DataRow("4 elves")]
    [DataRow("1 elf")]
    [DataRow("350 per day")]
    [DataRow("heaps")]
    [DataRow("1,200", DisplayName = "Comma")]
    [DataRow("+5", DisplayName = "Plus sign")]
    [DataRow(" 5", DisplayName = "Leading space")]
    [DataRow("5\n", DisplayName = "Trailing line break")]
    [DataRow("1.5", DisplayName = "Decimal")]
    [DataRow("99999999999999999999", DisplayName = "Too large for a long")]
    public void From_WhenRawIsNotPlainInteger_ReturnsText(string raw)
    {
        // Act
        var quantity = RawQuantity.From(raw);

        // Assert
        quantity.Text.ShouldBe(raw);
        quantity.Number.ShouldBeNull();
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void From_WhenRawIsEmpty_ReturnsNull(string? raw)
    {
        // Act
        var quantity = RawQuantity.From(raw);

        // Assert
        quantity.IsNull.ShouldBeTrue();
    }

    [TestMethod]
    public void IsNull_ForDefaultValue_ReturnsTrue()
    {
        // Arrange
        RawQuantity quantity = default;

        // Act
        var isNull = quantity.IsNull;

        // Assert
        isNull.ShouldBeTrue();
    }
}
