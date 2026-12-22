using System.Collections.Generic;
using System.Linq;
using Microsoft.DurableTask;
using Microsoft.Extensions.Logging;
using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Activities;
using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Models;
using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Orchestrators;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Requests.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;

namespace SFA.DAS.Employer.Finance.Jobs.UnitTests.Orchestrators;

[TestFixture]
public class FundingProjectionOrchestratorWhenRunning
{
    private static readonly DateTime StartedAt = new(2026, 1, 2, 9, 0, 0, DateTimeKind.Utc);

    private Mock<TaskOrchestrationContext> _context;
    private FundingProjectionOrchestratorInput _input;

    [SetUp]
    public void Setup()
    {
        _input = new FundingProjectionOrchestratorInput(
            Guid.NewGuid(), 12345, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            ApprenticeshipPageSize: 50, BatchSize: 50, MaxConcurrentBatches: 5);

        _context = new Mock<TaskOrchestrationContext>();
        _context.Setup(x => x.GetInput<FundingProjectionOrchestratorInput>()).Returns(() => _input);
        _context.Setup(x => x.CurrentUtcDateTime).Returns(StartedAt);
        SetupContext(new ImportLearnersContextResponse());
        SetupApprenticeships(isTransferOut: false, []);
        SetupApprenticeships(isTransferOut: true, []);
        SetupProcessApprenticeships(data => Success(data.Apprenticeships.Count));
        SetupProcessAwaitingPayment(data => Success(data.Summaries.Count));
    }

    [Test]
    public async Task Then_Every_Page_Of_Both_Streams_Is_Listed()
    {
        // Arrange
        SetupApprenticeships(isTransferOut: false, CreateApprenticeships(1, 120));
        SetupApprenticeships(isTransferOut: true, CreateApprenticeships(1001, 30));

        // Act
        await CreateOrchestrator().Run(_context.Object);

        // Assert
        foreach (var page in new[] { 1, 2, 3 })
        {
            _context.Verify(x => x.CallActivityAsync<CommittedApprenticeshipsResponse>(
                nameof(FundingProjectionActivities.GetCommittedApprenticeshipsActivity),
                It.Is<GetCommittedApprenticeshipsActivityInput>(i =>
                    i.AccountId == _input.AccountId &&
                    !i.IsTransferOut &&
                    i.PageNumber == page &&
                    i.PageSize == 50 &&
                    i.LastSuccessfulImportDate == _input.LastSuccessfulImportDate),
                It.IsAny<TaskOptions>()), Times.Once);
        }

        _context.Verify(x => x.CallActivityAsync<CommittedApprenticeshipsResponse>(
            nameof(FundingProjectionActivities.GetCommittedApprenticeshipsActivity),
            It.Is<GetCommittedApprenticeshipsActivityInput>(i => i.IsTransferOut && i.PageNumber == 1),
            It.IsAny<TaskOptions>()), Times.Once);
        _context.Verify(x => x.CallActivityAsync<CommittedApprenticeshipsResponse>(
            nameof(FundingProjectionActivities.GetCommittedApprenticeshipsActivity),
            It.Is<GetCommittedApprenticeshipsActivityInput>(i => i.IsTransferOut && i.PageNumber > 1),
            It.IsAny<TaskOptions>()), Times.Never);
    }

    [Test]
    public async Task Then_The_Apprenticeships_Are_Processed_In_Batches_And_The_Job_Is_Completed()
    {
        // Arrange
        var importContext = new ImportLearnersContextResponse
        {
            ProviderPaymentPriorities = [new ProviderPaymentPriority(10, 1)]
        };
        SetupContext(importContext);
        SetupApprenticeships(isTransferOut: false, CreateApprenticeships(1, 120));
        SetupApprenticeships(isTransferOut: true, CreateApprenticeships(1001, 30));
        var batches = CaptureProcessApprenticeships();

        // Act
        await CreateOrchestrator().Run(_context.Object);

        // Assert
        batches.Should().HaveCount(3);
        batches.SelectMany(b => b.Apprenticeships).Select(a => a.Id).Should().BeEquivalentTo(
            Enumerable.Range(1, 120).Concat(Enumerable.Range(1001, 30)).Select(i => (long)i));
        batches.Should().OnlyContain(b =>
            b.AccountId == _input.AccountId &&
            b.Apprenticeships.Count <= 50 &&
            b.ProviderPaymentPriorities == importContext.ProviderPaymentPriorities);
        VerifyJobPosted(payload =>
            payload.JobName == "ImportLearnersCost" &&
            payload.JobState == "Completed" &&
            payload.LastAttemptSuccessful &&
            payload.LastSuccessfulImportDate == StartedAt &&
            payload.LastAttemptedDate == StartedAt &&
            payload.TotalRecordsLastRun == 150 &&
            payload.FailedRecordsLastRun == 0);
    }

    [Test]
    public async Task Then_No_More_Than_The_Maximum_Number_Of_Batches_Run_At_Once()
    {
        // Arrange
        _input = _input with { BatchSize = 10, MaxConcurrentBatches = 2 };
        SetupApprenticeships(isTransferOut: false, CreateApprenticeships(1, 50));
        var pending = new List<TaskCompletionSource<ImportLearnersBatchResponse>>();
        var inFlight = 0;
        var maxInFlight = 0;
        _context
            .Setup(x => x.CallActivityAsync<ImportLearnersBatchResponse>(
                nameof(FundingProjectionActivities.ProcessApprenticeshipsActivity), It.IsAny<ProcessApprenticeshipsRequestData>(), It.IsAny<TaskOptions>()))
            .Returns((TaskName _, object data, TaskOptions _) =>
            {
                inFlight++;
                maxInFlight = Math.Max(maxInFlight, inFlight);
                var batch = new TaskCompletionSource<ImportLearnersBatchResponse>();
                pending.Add(batch);
                return batch.Task.ContinueWith(t =>
                {
                    inFlight--;
                    return t.Result;
                }, TaskContinuationOptions.ExecuteSynchronously);
            });

        // Act
        var run = CreateOrchestrator().Run(_context.Object);
        var completed = 0;
        while (completed < pending.Count)
        {
            pending[completed++].SetResult(Success(10));
        }
        await run;

        // Assert
        pending.Should().HaveCount(5);
        maxInFlight.Should().Be(2);
        VerifyJobPosted(payload => payload.JobState == "Completed" && payload.TotalRecordsLastRun == 50);
    }

    [Test]
    public async Task Then_Batches_Are_Processed_While_The_Remaining_Pages_Are_Still_Being_Listed()
    {
        // Arrange
        _input = _input with { ApprenticeshipPageSize = 10, BatchSize = 10 };
        var apprenticeships = CreateApprenticeships(1, 20);
        var secondPage = new TaskCompletionSource<CommittedApprenticeshipsResponse>();
        _context
            .Setup(x => x.CallActivityAsync<CommittedApprenticeshipsResponse>(
                nameof(FundingProjectionActivities.GetCommittedApprenticeshipsActivity),
                It.Is<GetCommittedApprenticeshipsActivityInput>(i => !i.IsTransferOut),
                It.IsAny<TaskOptions>()))
            .Returns((TaskName _, object input, TaskOptions _) => ((GetCommittedApprenticeshipsActivityInput)input).PageNumber == 1
                ? Task.FromResult(new CommittedApprenticeshipsResponse { TotalApprenticeshipsFound = 20, Apprenticeships = [.. apprenticeships.Take(10)] })
                : secondPage.Task);
        var batches = CaptureProcessApprenticeships();

        // Act
        var run = CreateOrchestrator().Run(_context.Object);

        // Assert
        batches.Should().ContainSingle()
            .Which.Apprenticeships.Select(a => a.Id).Should().BeEquivalentTo(Enumerable.Range(1, 10).Select(i => (long)i));
        run.IsCompleted.Should().BeFalse();

        secondPage.SetResult(new CommittedApprenticeshipsResponse { TotalApprenticeshipsFound = 20, Apprenticeships = [.. apprenticeships.Skip(10)] });
        await run;

        batches.Should().HaveCount(2);
        VerifyJobPosted(payload => payload.JobState == "Completed" && payload.TotalRecordsLastRun == 20);
    }

    [Test]
    public async Task Then_A_Batch_That_Fails_After_Retries_Fails_The_Job_But_The_Other_Batches_Still_Run()
    {
        // Arrange
        SetupApprenticeships(isTransferOut: false, CreateApprenticeships(1, 120));
        SetupProcessApprenticeships(data => data.Apprenticeships.Any(a => a.Id == 1)
            ? throw new InvalidOperationException("Batch failed")
            : Success(data.Apprenticeships.Count));

        // Act
        await CreateOrchestrator().Run(_context.Object);

        // Assert
        _context.Verify(x => x.CallActivityAsync<ImportLearnersBatchResponse>(
            nameof(FundingProjectionActivities.ProcessApprenticeshipsActivity),
            It.IsAny<ProcessApprenticeshipsRequestData>(),
            It.IsAny<TaskOptions>()), Times.Exactly(3));
        VerifyJobPosted(payload =>
            payload.JobState == "Failed" &&
            !payload.LastAttemptSuccessful &&
            payload.LastSuccessfulImportDate == DateTime.MinValue &&
            payload.LastAttemptedDate == StartedAt &&
            payload.TotalRecordsLastRun == 120 &&
            payload.FailedRecordsLastRun == 50);
    }

    [Test]
    public async Task Then_Failed_Records_In_A_Batch_Fail_The_Job()
    {
        // Arrange
        SetupApprenticeships(isTransferOut: false, CreateApprenticeships(1, 10));
        SetupProcessApprenticeships(data => new ImportLearnersBatchResponse
        {
            RecordsProcessed = data.Apprenticeships.Count,
            FailedRecordsCount = 1,
            FailedApprenticeshipIds = [1]
        });

        // Act
        await CreateOrchestrator().Run(_context.Object);

        // Assert
        VerifyJobPosted(payload =>
            payload.JobState == "Failed" &&
            payload.TotalRecordsLastRun == 10 &&
            payload.FailedRecordsLastRun == 1 &&
            payload.LastSuccessfulImportDate == DateTime.MinValue);
    }

    [Test]
    public async Task Then_The_Job_Is_Failed_When_The_Apprenticeships_Cannot_Be_Listed()
    {
        // Arrange
        _context
            .Setup(x => x.CallActivityAsync<CommittedApprenticeshipsResponse>(
                nameof(FundingProjectionActivities.GetCommittedApprenticeshipsActivity), It.IsAny<GetCommittedApprenticeshipsActivityInput>(), It.IsAny<TaskOptions>()))
            .ThrowsAsync(new InvalidOperationException("Commitments unavailable"));

        // Act
        await CreateOrchestrator().Run(_context.Object);

        // Assert
        _context.Verify(x => x.CallActivityAsync<ImportLearnersBatchResponse>(
            It.IsAny<TaskName>(), It.IsAny<object>(), It.IsAny<TaskOptions>()), Times.Never);
        VerifyJobPosted(payload => payload.JobState == "Failed" && !payload.LastAttemptSuccessful);
    }

    [Test]
    public async Task Then_The_Job_Is_Failed_When_The_Import_Context_Cannot_Be_Read()
    {
        // Arrange
        _context
            .Setup(x => x.CallActivityAsync<ImportLearnersContextResponse>(
                nameof(FundingProjectionActivities.GetImportLearnersContextActivity), It.IsAny<object>(), It.IsAny<TaskOptions>()))
            .ThrowsAsync(new InvalidOperationException("Finance unavailable"));

        // Act
        await CreateOrchestrator().Run(_context.Object);

        // Assert
        VerifyJobPosted(payload => payload.JobState == "Failed" && payload.TotalRecordsLastRun == 0);
    }

    [Test]
    public async Task Then_Summaries_Awaiting_The_Period_End_Payment_Are_Processed_Skipping_Those_Just_Imported()
    {
        // Arrange
        var paymentDate = new DateOnly(2025, 11, 1);
        SetupContext(new ImportLearnersContextResponse { PeriodEndPaymentDate = paymentDate });
        SetupApprenticeships(isTransferOut: false, CreateApprenticeships(1, 2));
        _context
            .Setup(x => x.CallActivityAsync<List<ApprenticeshipPaymentSummary>>(
                nameof(FundingProjectionActivities.GetApprenticeshipsAwaitingPaymentActivity),
                It.Is<GetApprenticeshipsAwaitingPaymentActivityInput>(i => i.AccountId == _input.AccountId && i.PaymentDate == paymentDate),
                It.IsAny<TaskOptions>()))
            .ReturnsAsync([
                new ApprenticeshipPaymentSummary { ApprenticeshipId = 1 },
                new ApprenticeshipPaymentSummary { ApprenticeshipId = 20 },
                new ApprenticeshipPaymentSummary { ApprenticeshipId = 21 }
            ]);
        var awaitingBatches = CaptureProcessAwaitingPayment();

        // Act
        await CreateOrchestrator().Run(_context.Object);

        // Assert
        var batch = awaitingBatches.Should().ContainSingle().Subject;
        batch.AccountId.Should().Be(_input.AccountId);
        batch.PaymentDate.Should().Be(paymentDate);
        batch.Summaries.Select(s => s.ApprenticeshipId).Should().BeEquivalentTo([20L, 21L]);
        VerifyJobPosted(payload => payload.JobState == "Completed" && payload.TotalRecordsLastRun == 4);
    }

    [Test]
    public async Task Then_Summaries_Are_Not_Checked_When_There_Is_No_Period_End()
    {
        // Act
        await CreateOrchestrator().Run(_context.Object);

        // Assert
        _context.Verify(x => x.CallActivityAsync<List<ApprenticeshipPaymentSummary>>(
            nameof(FundingProjectionActivities.GetApprenticeshipsAwaitingPaymentActivity), It.IsAny<object>(), It.IsAny<TaskOptions>()), Times.Never);
        VerifyJobPosted(payload => payload.JobState == "Completed" && payload.TotalRecordsLastRun == 0);
    }

    [Test]
    public async Task Then_Every_Activity_Is_Called_With_A_Retry_Policy()
    {
        // Arrange
        SetupApprenticeships(isTransferOut: false, CreateApprenticeships(1, 1));

        // Act
        await CreateOrchestrator().Run(_context.Object);

        // Assert
        _context.Verify(x => x.CallActivityAsync<ImportLearnersContextResponse>(
            It.IsAny<TaskName>(), It.IsAny<object>(), It.Is<TaskOptions>(o => o != null && o.Retry != null)), Times.Once);
        _context.Verify(x => x.CallActivityAsync<CommittedApprenticeshipsResponse>(
            It.IsAny<TaskName>(), It.IsAny<object>(), It.Is<TaskOptions>(o => o != null && o.Retry != null)), Times.Exactly(2));
        _context.Verify(x => x.CallActivityAsync<ImportLearnersBatchResponse>(
            It.IsAny<TaskName>(), It.IsAny<object>(), It.Is<TaskOptions>(o => o != null && o.Retry != null)), Times.Once);
        _context.Verify(x => x.CallActivityAsync(
            nameof(FundingProjectionActivities.PostJobActivity), It.IsAny<object>(), It.Is<TaskOptions>(o => o != null && o.Retry != null)), Times.Once);
    }

    private FundingProjectionOrchestrator CreateOrchestrator() =>
        new(Mock.Of<ILogger<FundingProjectionOrchestrator>>());

    private void SetupContext(ImportLearnersContextResponse response) =>
        _context
            .Setup(x => x.CallActivityAsync<ImportLearnersContextResponse>(
                nameof(FundingProjectionActivities.GetImportLearnersContextActivity), _input.AccountId, It.IsAny<TaskOptions>()))
            .ReturnsAsync(response);

    // Serves the apprenticeships a page at a time, as commitments would
    private void SetupApprenticeships(bool isTransferOut, List<CommittedApprenticeship> apprenticeships) =>
        _context
            .Setup(x => x.CallActivityAsync<CommittedApprenticeshipsResponse>(
                nameof(FundingProjectionActivities.GetCommittedApprenticeshipsActivity),
                It.Is<GetCommittedApprenticeshipsActivityInput>(i => i.IsTransferOut == isTransferOut),
                It.IsAny<TaskOptions>()))
            .ReturnsAsync((TaskName _, object input, TaskOptions _) =>
            {
                var page = (GetCommittedApprenticeshipsActivityInput)input;
                return new CommittedApprenticeshipsResponse
                {
                    TotalApprenticeshipsFound = apprenticeships.Count,
                    Apprenticeships = [.. apprenticeships.Skip((page.PageNumber - 1) * page.PageSize).Take(page.PageSize)]
                };
            });

    private void SetupProcessApprenticeships(Func<ProcessApprenticeshipsRequestData, ImportLearnersBatchResponse> process) =>
        _context
            .Setup(x => x.CallActivityAsync<ImportLearnersBatchResponse>(
                nameof(FundingProjectionActivities.ProcessApprenticeshipsActivity), It.IsAny<ProcessApprenticeshipsRequestData>(), It.IsAny<TaskOptions>()))
            .Returns((TaskName _, object data, TaskOptions _) =>
            {
                try
                {
                    return Task.FromResult(process((ProcessApprenticeshipsRequestData)data));
                }
                catch (Exception ex)
                {
                    return Task.FromException<ImportLearnersBatchResponse>(ex);
                }
            });

    private void SetupProcessAwaitingPayment(Func<ProcessAwaitingPaymentRequestData, ImportLearnersBatchResponse> process) =>
        _context
            .Setup(x => x.CallActivityAsync<ImportLearnersBatchResponse>(
                nameof(FundingProjectionActivities.ProcessAwaitingPaymentActivity), It.IsAny<ProcessAwaitingPaymentRequestData>(), It.IsAny<TaskOptions>()))
            .Returns((TaskName _, object data, TaskOptions _) => Task.FromResult(process((ProcessAwaitingPaymentRequestData)data)));

    private List<ProcessApprenticeshipsRequestData> CaptureProcessApprenticeships()
    {
        var batches = new List<ProcessApprenticeshipsRequestData>();
        SetupProcessApprenticeships(data =>
        {
            batches.Add(data);
            return Success(data.Apprenticeships.Count);
        });
        return batches;
    }

    private List<ProcessAwaitingPaymentRequestData> CaptureProcessAwaitingPayment()
    {
        var batches = new List<ProcessAwaitingPaymentRequestData>();
        SetupProcessAwaitingPayment(data =>
        {
            batches.Add(data);
            return Success(data.Summaries.Count);
        });
        return batches;
    }

    private void VerifyJobPosted(Func<PostJobRequestData, bool> matches) =>
        _context.Verify(x => x.CallActivityAsync(
            nameof(FundingProjectionActivities.PostJobActivity),
            It.Is<PostJobActivityInput>(value =>
                value.JobId == _input.JobId &&
                value.Payload.AccountId == _input.AccountId &&
                matches(value.Payload)),
            It.IsAny<TaskOptions>()), Times.Once);

    private static ImportLearnersBatchResponse Success(int recordsProcessed) =>
        new() { RecordsProcessed = recordsProcessed };

    private static List<CommittedApprenticeship> CreateApprenticeships(int firstId, int count) =>
        [.. Enumerable.Range(firstId, count).Select(id => new CommittedApprenticeship { Id = id })];
}
