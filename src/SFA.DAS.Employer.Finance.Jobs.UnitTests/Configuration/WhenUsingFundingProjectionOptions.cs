using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Models;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Configuration;

namespace SFA.DAS.Employer.Finance.Jobs.UnitTests.Configuration;

public class WhenUsingFundingProjectionOptions
{
    [TestCase(null, FundingProjectionOptions.DefaultApprenticeshipPageSize)]
    [TestCase(0, FundingProjectionOptions.DefaultApprenticeshipPageSize)]
    [TestCase(250, 250)]
    [TestCase(5000, 1000)]
    public void Then_Apprenticeship_Page_Size_Is_Bounded(int? configuredValue, int expectedValue) =>
        FundingProjectionOptions.GetApprenticeshipPageSizeOrDefault(configuredValue).Should().Be(expectedValue);

    [TestCase(null, FundingProjectionOptions.DefaultBatchSize)]
    [TestCase(-1, FundingProjectionOptions.DefaultBatchSize)]
    [TestCase(25, 25)]
    [TestCase(5000, 1000)]
    public void Then_Batch_Size_Is_Bounded(int? configuredValue, int expectedValue) =>
        FundingProjectionOptions.GetBatchSizeOrDefault(configuredValue).Should().Be(expectedValue);

    [TestCase(null, FundingProjectionOptions.DefaultMaxConcurrentBatches)]
    [TestCase(0, FundingProjectionOptions.DefaultMaxConcurrentBatches)]
    [TestCase(10, 10)]
    [TestCase(500, 50)]
    public void Then_Max_Concurrent_Batches_Is_Bounded(int? configuredValue, int expectedValue) =>
        FundingProjectionOptions.GetMaxConcurrentBatchesOrDefault(configuredValue).Should().Be(expectedValue);

    [TestCase(null, FundingProjectionOptions.DefaultHistoryRetentionHours)]
    [TestCase(0, FundingProjectionOptions.DefaultHistoryRetentionHours)]
    [TestCase(48, 48)]
    [TestCase(10000, 720)]
    public void Then_History_Retention_Is_Bounded(int? configuredValue, int expectedValue) =>
        FundingProjectionOptions.GetHistoryRetentionHoursOrDefault(configuredValue).Should().Be(expectedValue);

    [Test]
    public void Then_The_Orchestrator_Input_Carries_The_Bounded_Options()
    {
        var importEvent = new ImportLearnersCostEvent(Guid.NewGuid(), 12345, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var options = new FundingProjectionOptions { ApprenticeshipPageSize = 0, BatchSize = 5000, MaxConcurrentBatches = 3 };

        var input = FundingProjectionOrchestratorInput.From(importEvent, options);

        input.Should().Be(new FundingProjectionOrchestratorInput(
            importEvent.JobId,
            importEvent.AccountId,
            importEvent.LastSuccessfulImportDate,
            FundingProjectionOptions.DefaultApprenticeshipPageSize,
            1000,
            3));
    }
}
