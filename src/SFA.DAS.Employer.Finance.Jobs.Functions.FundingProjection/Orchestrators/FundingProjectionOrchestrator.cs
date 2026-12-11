using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;
using Microsoft.Extensions.Logging;
using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Activities;
using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Models;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Requests.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;

namespace SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Orchestrators;

public class FundingProjectionOrchestrator(ILogger<FundingProjectionOrchestrator> logger)
{
    public const string JobName = "ImportLearnersCost";

    private static readonly TaskOptions RetryOptions = TaskOptions.FromRetryPolicy(
        new RetryPolicy(3, TimeSpan.FromSeconds(5), backoffCoefficient: 2));

    [Function(nameof(FundingProjectionOrchestrator))]
    public async Task Run([OrchestrationTrigger] TaskOrchestrationContext context)
    {
        var replaySafeLogger = context.CreateReplaySafeLogger(nameof(FundingProjectionOrchestrator)) ?? logger;
        var input = context.GetInput<FundingProjectionOrchestratorInput>()
            ?? throw new InvalidOperationException("Funding projection orchestrator input is required.");
        var attemptedDate = context.CurrentUtcDateTime;
        var totals = new ImportTotals();

        replaySafeLogger.LogInformation(
            "FundingProjectionOrchestrator started for AccountId {AccountId}, JobId {JobId}. BatchSize {BatchSize}, MaxConcurrentBatches {MaxConcurrentBatches}",
            input.AccountId,
            input.JobId,
            input.BatchSize,
            input.MaxConcurrentBatches);

        try
        {
            var importContext = await context.CallActivityAsync<ImportLearnersContextResponse>(
                nameof(FundingProjectionActivities.GetImportLearnersContextActivity), input.AccountId, RetryOptions);

            var apprenticeships = new List<CommittedApprenticeship>();
            apprenticeships.AddRange(await GetCommittedApprenticeships(context, input, isTransferOut: false));
            apprenticeships.AddRange(await GetCommittedApprenticeships(context, input, isTransferOut: true));

            replaySafeLogger.LogInformation(
                "Found {ApprenticeshipCount} committed apprenticeships for AccountId {AccountId}",
                apprenticeships.Count,
                input.AccountId);

            await ProcessInBatches(
                apprenticeships,
                input,
                batch => context.CallActivityAsync<ImportLearnersBatchResponse>(
                    nameof(FundingProjectionActivities.ProcessApprenticeshipsActivity),
                    new ProcessApprenticeshipsRequestData(input.AccountId, importContext.PeriodEndPaymentDate, importContext.ProviderPaymentPriorities, batch),
                    RetryOptions),
                totals,
                replaySafeLogger);

            if (importContext.PeriodEndPaymentDate is { } paymentDate)
            {
                await ProcessSummariesAwaitingPayment(context, input, paymentDate, apprenticeships, totals, replaySafeLogger);
            }
        }
        catch (Exception exception)
        {
            totals.FailureReason = exception.Message;

            replaySafeLogger.LogError(
                exception,
                "FundingProjectionOrchestrator failed for AccountId {AccountId}, JobId {JobId}: {ErrorMessage}",
                input.AccountId,
                input.JobId,
                exception.Message);
        }

        var isSuccessful = totals.FailureReason is null && totals.FailedRecords == 0;

        await context.CallActivityAsync(
            nameof(FundingProjectionActivities.PostJobActivity),
            new PostJobActivityInput(input.JobId, new PostJobRequestData
            {
                AccountId = input.AccountId,
                JobName = JobName,
                JobState = isSuccessful ? "Completed" : "Failed",
                // A failed import is redone in full next time, so the last successful date is only moved on success
                LastSuccessfulImportDate = isSuccessful ? attemptedDate : DateTime.MinValue,
                LastAttemptedDate = attemptedDate,
                LastAttemptSuccessful = isSuccessful,
                TotalRecordsLastRun = totals.RecordsProcessed,
                FailedRecordsLastRun = totals.FailedRecords,
            }),
            RetryOptions);

        replaySafeLogger.LogInformation(
            "FundingProjectionOrchestrator completed for AccountId {AccountId}, JobId {JobId}. Successful {IsSuccessful}, Records {RecordsProcessed}, FailedRecords {FailedRecords}, FailedBatches {FailedBatches}",
            input.AccountId,
            input.JobId,
            isSuccessful,
            totals.RecordsProcessed,
            totals.FailedRecords,
            totals.FailedBatches);
    }

    private static async Task<List<CommittedApprenticeship>> GetCommittedApprenticeships(
        TaskOrchestrationContext context,
        FundingProjectionOrchestratorInput input,
        bool isTransferOut)
    {
        Task<CommittedApprenticeshipsResponse> GetPage(int pageNumber) =>
            context.CallActivityAsync<CommittedApprenticeshipsResponse>(
                nameof(FundingProjectionActivities.GetCommittedApprenticeshipsActivity),
                new GetCommittedApprenticeshipsActivityInput(input.AccountId, isTransferOut, input.LastSuccessfulImportDate, pageNumber, input.ApprenticeshipPageSize),
                RetryOptions);

        var firstPage = await GetPage(1);
        var apprenticeships = new List<CommittedApprenticeship>(firstPage.Apprenticeships);

        var totalPages = (int)Math.Ceiling((double)firstPage.TotalApprenticeshipsFound / input.ApprenticeshipPageSize);

        foreach (var pageNumbers in Enumerable.Range(2, Math.Max(totalPages - 1, 0)).Chunk(input.MaxConcurrentBatches))
        {
            var pages = await Task.WhenAll(pageNumbers.Select(GetPage));
            apprenticeships.AddRange(pages.SelectMany(p => p.Apprenticeships));
        }

        return apprenticeships;
    }

    private static async Task ProcessSummariesAwaitingPayment(
        TaskOrchestrationContext context,
        FundingProjectionOrchestratorInput input,
        DateOnly paymentDate,
        List<CommittedApprenticeship> importedApprenticeships,
        ImportTotals totals,
        ILogger replaySafeLogger)
    {
        var summaries = await context.CallActivityAsync<List<ApprenticeshipPaymentSummary>>(
            nameof(FundingProjectionActivities.GetApprenticeshipsAwaitingPaymentActivity),
            new GetApprenticeshipsAwaitingPaymentActivityInput(input.AccountId, paymentDate),
            RetryOptions) ?? [];

        // The apprenticeships just imported already have this period end's payment, so only the rest are checked
        var importedApprenticeshipIds = importedApprenticeships.Select(a => a.Id).ToHashSet();
        var summariesAwaitingPayment = summaries
            .Where(s => !importedApprenticeshipIds.Contains(s.ApprenticeshipId))
            .ToList();

        replaySafeLogger.LogInformation(
            "Found {SummaryCount} summaries awaiting the {PaymentDate} payment for AccountId {AccountId}",
            summariesAwaitingPayment.Count,
            paymentDate,
            input.AccountId);

        await ProcessInBatches(
            summariesAwaitingPayment,
            input,
            batch => context.CallActivityAsync<ImportLearnersBatchResponse>(
                nameof(FundingProjectionActivities.ProcessAwaitingPaymentActivity),
                new ProcessAwaitingPaymentRequestData(input.AccountId, paymentDate, batch),
                RetryOptions),
            totals,
            replaySafeLogger);
    }

    private static async Task ProcessInBatches<T>(
        List<T> items,
        FundingProjectionOrchestratorInput input,
        Func<List<T>, Task<ImportLearnersBatchResponse>> processBatch,
        ImportTotals totals,
        ILogger replaySafeLogger)
    {
        var activeBatches = new List<(int Size, Task<ImportLearnersBatchResponse> Task)>();

        foreach (var batch in items.Chunk(input.BatchSize))
        {
            while (activeBatches.Count >= input.MaxConcurrentBatches)
            {
                await ObserveOneBatch(activeBatches, input, totals, replaySafeLogger);
            }

            activeBatches.Add((batch.Length, processBatch([.. batch])));
        }

        while (activeBatches.Count > 0)
        {
            await ObserveOneBatch(activeBatches, input, totals, replaySafeLogger);
        }
    }

    private static async Task ObserveOneBatch(
        List<(int Size, Task<ImportLearnersBatchResponse> Task)> activeBatches,
        FundingProjectionOrchestratorInput input,
        ImportTotals totals,
        ILogger replaySafeLogger)
    {
        var completedTask = await Task.WhenAny(activeBatches.Select(b => b.Task));
        var completedBatch = activeBatches.First(b => b.Task == completedTask);
        activeBatches.Remove(completedBatch);

        try
        {
            var result = await completedTask;
            totals.RecordsProcessed += result.RecordsProcessed;
            totals.FailedRecords += result.FailedRecordsCount;

            if (result.FailedRecordsCount > 0)
            {
                replaySafeLogger.LogWarning(
                    "{FailedRecords} of {RecordsProcessed} apprenticeships failed in a batch for AccountId {AccountId}: {FailedApprenticeshipIds}",
                    result.FailedRecordsCount,
                    result.RecordsProcessed,
                    input.AccountId,
                    string.Join(",", result.FailedApprenticeshipIds));
            }
        }
        catch (Exception exception)
        {
            totals.RecordsProcessed += completedBatch.Size;
            totals.FailedRecords += completedBatch.Size;
            totals.FailedBatches++;

            replaySafeLogger.LogError(
                exception,
                "A batch of {BatchSize} apprenticeships failed after retries for AccountId {AccountId}. Continuing with the remaining batches.",
                completedBatch.Size,
                input.AccountId);
        }
    }

    private sealed class ImportTotals
    {
        public int RecordsProcessed { get; set; }
        public int FailedRecords { get; set; }
        public int FailedBatches { get; set; }
        public string? FailureReason { get; set; }
    }
}
