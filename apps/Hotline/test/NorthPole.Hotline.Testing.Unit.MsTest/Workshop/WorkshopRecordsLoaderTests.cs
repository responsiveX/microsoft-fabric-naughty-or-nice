using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Testing.Unit.MsTest.TestData;
using NorthPole.Hotline.Workshop;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Workshop;

[TestClass]
public class WorkshopRecordsLoaderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 4, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task Load_WhenReaderReturnsRecords_ReplacesRecordsAndStampsLoadTime()
    {
        // Arrange
        var reader = new Mock<IWorkshopRecordReader>();
        reader.Setup(r => r.ReadAll(It.IsAny<CancellationToken>())).ReturnsAsync(WorkshopRecords.CreateCountry("AU", 3, 2));
        var state = new WorkshopRecordsState();
        var subject = CreateSubject(reader.Object, state);

        // Act
        var loaded = await subject.Load(CancellationToken.None);

        // Assert
        loaded.ShouldBeTrue();
        state.Records.ShouldNotBeNull().Count.ShouldBe(5);
        state.Loaded.ShouldBe(Now);
        state.LastLoadError.ShouldBeNull();
    }

    [TestMethod]
    public async Task Load_WhenReaderFails_ReturnsFalseAndRecordsError()
    {
        // Arrange
        var reader = new Mock<IWorkshopRecordReader>();
        reader
            .Setup(r => r.ReadAll(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The blob was not found."));
        var state = new WorkshopRecordsState();
        var subject = CreateSubject(reader.Object, state);

        // Act
        var loaded = await subject.Load(CancellationToken.None);

        // Assert
        loaded.ShouldBeFalse();
        state.Records.ShouldBeNull();
        state.Loaded.ShouldBeNull();
        state.LastLoadError.ShouldBe("The blob was not found.");
    }

    [TestMethod]
    public async Task Load_WhenRecordsAreNotValid_ReturnsFalseAndKeepsCurrentRecords()
    {
        // Arrange
        var reader = new Mock<IWorkshopRecordReader>();
        reader.Setup(r => r.ReadAll(It.IsAny<CancellationToken>())).ReturnsAsync([WorkshopRecords.Create("AU", 2, 1)]);
        var state = new WorkshopRecordsState();
        var currentRecords = new WorkshopRecordSet(WorkshopRecords.CreateCountry("AU", 1));
        state.Replace(currentRecords, Now);
        var subject = CreateSubject(reader.Object, state);

        // Act
        var loaded = await subject.Load(CancellationToken.None);

        // Assert
        loaded.ShouldBeFalse();
        state.Records.ShouldBeSameAs(currentRecords);
        state.LastLoadError.ShouldNotBeNull().ShouldContain("page 2");
    }

    [TestMethod]
    public async Task Load_AfterFailedLoad_ClearsError()
    {
        // Arrange
        var reader = new Mock<IWorkshopRecordReader>();
        reader
            .SetupSequence(r => r.ReadAll(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The blob was not found."))
            .ReturnsAsync(WorkshopRecords.CreateCountry("AU", 1));
        var state = new WorkshopRecordsState();
        var subject = CreateSubject(reader.Object, state);
        await subject.Load(CancellationToken.None);

        // Act
        var loaded = await subject.Load(CancellationToken.None);

        // Assert
        loaded.ShouldBeTrue();
        state.LastLoadError.ShouldBeNull();
    }

    [TestMethod]
    public async Task Load_WhenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var reader = new Mock<IWorkshopRecordReader>();
        reader.Setup(r => r.ReadAll(It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException());
        var subject = CreateSubject(reader.Object, new WorkshopRecordsState());

        // Act
        var act = () => subject.Load(CancellationToken.None);

        // Assert
        await act.ShouldThrowAsync<OperationCanceledException>();
    }

    private static WorkshopRecordsLoader CreateSubject(IWorkshopRecordReader reader, WorkshopRecordsState state) =>
        new(reader, state, new FakeTimeProvider(Now), NullLogger<WorkshopRecordsLoader>.Instance);
}
