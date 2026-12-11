using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Configuration;

namespace SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Models;

public sealed record FundingProjectionOrchestratorInput(
    Guid JobId,
    long AccountId,
    DateTime? LastSuccessfulImportDate,
    int ApprenticeshipPageSize,
    int BatchSize,
    int MaxConcurrentBatches)
{
    public static FundingProjectionOrchestratorInput From(ImportLearnersCostEvent importEvent, FundingProjectionOptions options) =>
        new(
            importEvent.JobId,
            importEvent.AccountId,
            importEvent.LastSuccessfulImportDate,
            FundingProjectionOptions.GetApprenticeshipPageSizeOrDefault(options.ApprenticeshipPageSize),
            FundingProjectionOptions.GetBatchSizeOrDefault(options.BatchSize),
            FundingProjectionOptions.GetMaxConcurrentBatchesOrDefault(options.MaxConcurrentBatches));
}
