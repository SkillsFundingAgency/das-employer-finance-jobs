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

            var importedApprenticeshipIds = await ImportCommittedApprenticeships(context, input, importContext, totals, replaySafeLogger);

            if (importContext.PeriodEndPaymentDate is { } paymentDate)
            {
                await ProcessSummariesAwaitingPayment(context, input, paymentDate, importedApprenticeshipIds, totals, replaySafeLogger);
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

    // Pages are listed and batches processed side by side, sharing the MaxConcurrentBatches slots, so processing
    // starts as soon as the first page arrives rather than after every page has been listed
    private static async Task<HashSet<long>> ImportCommittedApprenticeships(
        TaskOrchestrationContext context,
        FundingProjectionOrchestratorInput input,
        ImportLearnersContextResponse importContext,
        ImportTotals totals,
        ILogger replaySafeLogger)
    {
        var pendingPages = new Queue<GetCommittedApprenticeshipsActivityInput>([FirstPage(input, isTransferOut: false), FirstPage(input, isTransferOut: true)]);
        var activePages = new List<(GetCommittedApprenticeshipsActivityInput Page, Task<CommittedApprenticeshipsResponse> Task)>();
        var activeBatches = new List<(int Size, Task<ImportLearnersBatchResponse> Task)>();
        var unbatched = new List<CommittedApprenticeship>();
        var importedApprenticeshipIds = new HashSet<long>();

        while (pendingPages.Count > 0 || activePages.Count > 0 || unbatched.Count > 0 || activeBatches.Count > 0)
        {
            var listingFinished = pendingPages.Count == 0 && activePages.Count == 0;

            // Batches take free slots first, so listing only gets ahead of processing by a batch's worth of learners
            while (activePages.Count + activeBatches.Count < input.MaxConcurrentBatches &&
                   (unbatched.Count >= input.BatchSize || (listingFinished && unbatched.Count > 0)))
            {
                var batch = unbatched.Take(input.BatchSize).ToList();
                unbatched.RemoveRange(0, batch.Count);
                activeBatches.Add((batch.Count, context.CallActivityAsync<ImportLearnersBatchResponse>(
                    nameof(FundingProjectionActivities.ProcessApprenticeshipsActivity),
                    new ProcessApprenticeshipsRequestData(input.AccountId, importContext.PeriodEndPaymentDate, importContext.ProviderPaymentPriorities, batch),
                    RetryOptions)));
            }

            while (activePages.Count + activeBatches.Count < input.MaxConcurrentBatches && pendingPages.Count > 0)
            {
                var page = pendingPages.Dequeue();
                activePages.Add((page, context.CallActivityAsync<CommittedApprenticeshipsResponse>(
                    nameof(FundingProjectionActivities.GetCommittedApprenticeshipsActivity), page, RetryOptions)));
            }

            var completedTask = await Task.WhenAny(activePages.Select(p => (Task)p.Task).Concat(activeBatches.Select(b => b.Task)));

            var completedPage = activePages.FirstOrDefault(p => p.Task == completedTask);
            if (completedPage.Task is null)
            {
                var completedBatch = activeBatches.First(b => b.Task == completedTask);
                activeBatches.Remove(completedBatch);
                await ObserveBatch(completedBatch, input, totals, replaySafeLogger);
                continue;
            }

            activePages.Remove(completedPage);
            var response = await completedPage.Task;

            if (completedPage.Page.PageNumber == 1)
            {
                var totalPages = (int)Math.Ceiling((double)response.TotalApprenticeshipsFound / input.ApprenticeshipPageSize);
                foreach (var pageNumber in Enumerable.Range(2, Math.Max(totalPages - 1, 0)))
                {
                    pendingPages.Enqueue(completedPage.Page with { PageNumber = pageNumber });
                }

                replaySafeLogger.LogInformation(
                    "Found {ApprenticeshipCount} committed apprenticeships (IsTransferOut {IsTransferOut}) for AccountId {AccountId}",
                    response.TotalApprenticeshipsFound,
                    completedPage.Page.IsTransferOut,
                    input.AccountId);
            }

            unbatched.AddRange(response.Apprenticeships);
            importedApprenticeshipIds.UnionWith(response.Apprenticeships.Select(a => a.Id));
        }

        return importedApprenticeshipIds;
    }

    private static GetCommittedApprenticeshipsActivityInput FirstPage(FundingProjectionOrchestratorInput input, bool isTransferOut) =>
        new(input.AccountId, isTransferOut, input.LastSuccessfulImportDate, 1, input.ApprenticeshipPageSize);

    private static async Task ProcessSummariesAwaitingPayment(
        TaskOrchestrationContext context,
        FundingProjectionOrchestratorInput input,
        DateOnly paymentDate,
        HashSet<long> importedApprenticeshipIds,
        ImportTotals totals,
        ILogger replaySafeLogger)
    {
        var summaries = await context.CallActivityAsync<List<ApprenticeshipPaymentSummary>>(
            nameof(FundingProjectionActivities.GetApprenticeshipsAwaitingPaymentActivity),
            new GetApprenticeshipsAwaitingPaymentActivityInput(input.AccountId, paymentDate),
            RetryOptions) ?? [];

        // The apprenticeships just imported already have this period end's payment, so only the rest are checked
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

        await ObserveBatch(completedBatch, input, totals, replaySafeLogger);
    }

    private static async Task ObserveBatch(
        (int Size, Task<ImportLearnersBatchResponse> Task) completedBatch,
        FundingProjectionOrchestratorInput input,
        ImportTotals totals,
        ILogger replaySafeLogger)
    {
        try
        {
            var result = await completedBatch.Task;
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
