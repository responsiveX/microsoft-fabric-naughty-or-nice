using System.Text;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Data.Azure.Blobs;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Data;

[TestClass]
public class WorkshopRecordsCsvParserTests
{
    private const string Header =
        "ApiPage,ReportId,CountryCode,WorkbenchName,GiftTier,AgeRange,GiftsOnHand,ProductionRatePerDay,ElvesAssigned,ReportedAt,ReportedBy";

    [TestMethod]
    public void Parse_ForGeneratorOutput_ReturnsEveryValueAsWritten()
    {
        // Arrange
        var csv = $"""
            {Header}
            1,c5bc0151-efda-4b57-b81a-3022620f1a7b,AU,Bench 05 - Holly Lane,Sleigh-Grade,3 to 5,1074,10,1 elf,2026-11-18T11:47:41Z,Buttons
            2,24a5ba2e-3468-4a97-a889-0df34de0d082,AU,Bench 43 - Pudding Lane,Big Bow,six-ish to eight,heaps,-17,4 elves,2026-11-20T12:04:29Z,Pudding
            """;

        // Act
        var records = WorkshopRecordsCsvParser.Parse(ToStream(csv));

        // Assert
        records.ShouldBe(
            [
                new WorkshopApiRecord
                {
                    ApiPage = 1,
                    ReportId = "c5bc0151-efda-4b57-b81a-3022620f1a7b",
                    CountryCode = "AU",
                    WorkbenchName = "Bench 05 - Holly Lane",
                    GiftTier = "Sleigh-Grade",
                    AgeRange = "3 to 5",
                    GiftsOnHand = "1074",
                    ProductionRatePerDay = "10",
                    ElvesAssigned = "1 elf",
                    ReportedAt = "2026-11-18T11:47:41Z",
                    ReportedBy = "Buttons",
                },
                new WorkshopApiRecord
                {
                    ApiPage = 2,
                    ReportId = "24a5ba2e-3468-4a97-a889-0df34de0d082",
                    CountryCode = "AU",
                    WorkbenchName = "Bench 43 - Pudding Lane",
                    GiftTier = "Big Bow",
                    AgeRange = "six-ish to eight",
                    GiftsOnHand = "heaps",
                    ProductionRatePerDay = "-17",
                    ElvesAssigned = "4 elves",
                    ReportedAt = "2026-11-20T12:04:29Z",
                    ReportedBy = "Pudding",
                },
            ]
        );
    }

    [TestMethod]
    public void Parse_WhenColumnsAreReorderedWithExtraColumn_ReadsColumnsByName()
    {
        // Arrange
        var csv = """
            ReportedBy,Extra,ReportedAt,ElvesAssigned,ProductionRatePerDay,GiftsOnHand,AgeRange,GiftTier,WorkbenchName,CountryCode,ReportId,ApiPage
            Holly,ignored,2026-11-18T09:30:51Z,5,50,3159,0-2,Sleigh-Grade,Bench 01 - Tinsel Row,AU,r-1,3
            """;

        // Act
        var record = WorkshopRecordsCsvParser.Parse(ToStream(csv)).ShouldHaveSingleItem();

        // Assert
        record.ApiPage.ShouldBe(3);
        record.ReportId.ShouldBe("r-1");
        record.ReportedBy.ShouldBe("Holly");
        record.GiftsOnHand.ShouldBe("3159");
    }

    [TestMethod]
    public void Parse_WhenFieldIsQuotedWithComma_ReadsOneValue()
    {
        // Arrange
        var csv = $"""
            {Header}
            1,r-1,AU,"Bench 01 - Tinsel Row, East",Sleigh-Grade,0-2,"1,200",50,5,2026-11-18T09:30:51Z,Holly
            """;

        // Act
        var record = WorkshopRecordsCsvParser.Parse(ToStream(csv)).ShouldHaveSingleItem();

        // Assert
        record.WorkbenchName.ShouldBe("Bench 01 - Tinsel Row, East");
        record.GiftsOnHand.ShouldBe("1,200");
        record.ReportedBy.ShouldBe("Holly");
    }

    [TestMethod]
    public void Parse_WhenValuesHaveSpacesOrAreEmpty_KeepsThemAsWritten()
    {
        // Arrange
        var csv = $"""
            {Header}
            1,r-1,AU,Bench 01 - Tinsel Row,Sleigh-Grade,0-2, 5,,5 ,2026-11-18T09:30:51Z,Holly
            """;

        // Act
        var record = WorkshopRecordsCsvParser.Parse(ToStream(csv)).ShouldHaveSingleItem();

        // Assert
        record.GiftsOnHand.ShouldBe(" 5");
        record.ProductionRatePerDay.ShouldBe("");
        record.ElvesAssigned.ShouldBe("5 ");
    }

    [TestMethod]
    public void Parse_WhenFileHasByteOrderMark_ReadsFirstColumn()
    {
        // Arrange
        var csv = $"""
            {Header}
            1,r-1,AU,Bench 01 - Tinsel Row,Sleigh-Grade,0-2,3159,50,5,2026-11-18T09:30:51Z,Holly
            """;
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();

        // Act
        var record = WorkshopRecordsCsvParser.Parse(new MemoryStream(bytes)).ShouldHaveSingleItem();

        // Assert
        record.ApiPage.ShouldBe(1);
    }

    [TestMethod]
    public void Parse_WhenFileHasOnlyHeader_ReturnsNoRecords()
    {
        // Act
        var records = WorkshopRecordsCsvParser.Parse(ToStream(Header));

        // Assert
        records.ShouldBeEmpty();
    }

    [TestMethod]
    public void Parse_WhenFileIsEmpty_ThrowsInvalidDataException()
    {
        // Act
        var act = () => WorkshopRecordsCsvParser.Parse(ToStream(""));

        // Assert
        Should.Throw<InvalidDataException>(act).Message.ShouldContain("empty");
    }

    [TestMethod]
    public void Parse_WhenColumnIsMissing_ThrowsInvalidDataExceptionNamingColumn()
    {
        // Arrange
        var csv = Header.Replace(",WorkbenchName", "", StringComparison.Ordinal);

        // Act
        var act = () => WorkshopRecordsCsvParser.Parse(ToStream(csv));

        // Assert
        Should.Throw<InvalidDataException>(act).Message.ShouldContain("no WorkbenchName column");
    }

    [TestMethod]
    public void Parse_WhenColumnIsWorkbenchId_ThrowsInvalidDataExceptionNamingWorkbenchName()
    {
        // Arrange
        var csv = Header.Replace("WorkbenchName", "WorkbenchId", StringComparison.Ordinal);

        // Act
        var act = () => WorkshopRecordsCsvParser.Parse(ToStream(csv));

        // Assert
        Should.Throw<InvalidDataException>(act).Message.ShouldContain("no WorkbenchName column");
    }

    [TestMethod]
    public void Parse_WhenRowHasTooFewFields_ThrowsInvalidDataExceptionWithLineNumber()
    {
        // Arrange
        var csv = $"""
            {Header}
            1,r-1,AU,Bench 01 - Tinsel Row,Sleigh-Grade,0-2,3159,50,5,2026-11-18T09:30:51Z,Holly
            1,r-2,AU,Bench 02 - Tinsel Row,Sleigh-Grade,0-2,3159,50
            """;

        // Act
        var act = () => WorkshopRecordsCsvParser.Parse(ToStream(csv));

        // Assert
        Should.Throw<InvalidDataException>(act).Message.ShouldContain("Line 3");
    }

    [TestMethod]
    [DataRow("one")]
    [DataRow("")]
    [DataRow("-1")]
    public void Parse_WhenApiPageIsNotWholeNumber_ThrowsInvalidDataException(string apiPage)
    {
        // Arrange
        var csv = $"""
            {Header}
            {apiPage},r-1,AU,Bench 01 - Tinsel Row,Sleigh-Grade,0-2,3159,50,5,2026-11-18T09:30:51Z,Holly
            """;

        // Act
        var act = () => WorkshopRecordsCsvParser.Parse(ToStream(csv));

        // Assert
        Should.Throw<InvalidDataException>(act).Message.ShouldContain("ApiPage");
    }

    private static MemoryStream ToStream(string csv) => new(Encoding.UTF8.GetBytes(csv));
}
