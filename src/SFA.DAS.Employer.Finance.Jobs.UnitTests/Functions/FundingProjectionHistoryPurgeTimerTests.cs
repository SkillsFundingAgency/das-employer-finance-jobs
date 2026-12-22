using System.Linq;
using System.Threading;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Functions.TimerTriggers;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Configuration;
using SFA.DAS.Employer.Finance.Jobs.UnitTests.Helpers;

namespace SFA.DAS.Employer.Finance.Jobs.UnitTests.Functions;

public class WhenPurgingFundingProjectionHistory
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);

    [TestCase(0, 24)]
    [TestCase(6, 6)]
    public async Task Then_Finished_Orchestrations_Older_Than_The_Retention_Period_Are_Purged(int configuredHours, int expectedHours)
    {
        // Arrange
        var client = new Mock<FakeDurableTaskClient> { CallBase = true };
        PurgeInstancesFilter? filter = null;
        client
            .Setup(c => c.PurgeAllInstancesAsync(It.IsAny<PurgeInstancesFilter>(), It.IsAny<CancellationToken>()))
            .Callback<PurgeInstancesFilter, CancellationToken>((f, _) => filter = f)
            .ReturnsAsync(new PurgeResult(3));
        var timeProvider = new Mock<TimeProvider>();
        timeProvider.Setup(t => t.GetUtcNow()).Returns(Now);
        var timer = new FundingProjectionHistoryPurgeTimer(
            Mock.Of<ILogger<FundingProjectionHistoryPurgeTimer>>(),
            Options.Create(new FundingProjectionOptions { HistoryRetentionHours = configuredHours }),
            timeProvider.Object);

        // Act
        await timer.Run(new TimerInfo(), client.Object, CancellationToken.None);

        // Assert
        filter.Should().NotBeNull();
        filter!.CreatedTo.Should().Be(Now.AddHours(-expectedHours));
        filter.Statuses!.Should().BeEquivalentTo([
            OrchestrationRuntimeStatus.Completed,
            OrchestrationRuntimeStatus.Failed,
            OrchestrationRuntimeStatus.Terminated
        ]);
        filter.Statuses.Should().NotContain(OrchestrationRuntimeStatus.Running);
    }
}
