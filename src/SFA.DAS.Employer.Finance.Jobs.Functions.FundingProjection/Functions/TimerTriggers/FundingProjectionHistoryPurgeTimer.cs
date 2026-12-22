using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Configuration;

namespace SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Functions.TimerTriggers;

public class FundingProjectionHistoryPurgeTimer(
    ILogger<FundingProjectionHistoryPurgeTimer> logger,
    IOptions<FundingProjectionOptions> options,
    TimeProvider timeProvider)
{
    private static readonly OrchestrationRuntimeStatus[] FinishedStatuses =
    [
        OrchestrationRuntimeStatus.Completed,
        OrchestrationRuntimeStatus.Failed,
        OrchestrationRuntimeStatus.Terminated
    ];

    [Function(nameof(FundingProjectionHistoryPurgeTimer))]
    public async Task Run(
        [TimerTrigger("0 0 * * * *")] TimerInfo timer,
        [DurableClient] DurableTaskClient client,
        CancellationToken cancellationToken)
    {
        var retentionHours = FundingProjectionOptions.GetHistoryRetentionHoursOrDefault(options.Value.HistoryRetentionHours);
        var createdTo = timeProvider.GetUtcNow().AddHours(-retentionHours);

        var result = await client.PurgeAllInstancesAsync(
            new PurgeInstancesFilter(DateTimeOffset.UnixEpoch, createdTo, FinishedStatuses),
            cancellationToken);

        logger.LogInformation(
            "Purged {PurgedInstanceCount} finished funding projection orchestrations created before {CreatedTo}",
            result.PurgedInstanceCount,
            createdTo);
    }
}
