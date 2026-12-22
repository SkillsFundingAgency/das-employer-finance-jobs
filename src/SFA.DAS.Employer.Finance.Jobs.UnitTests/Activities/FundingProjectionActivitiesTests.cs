using System.Collections.Generic;
using System.Threading;
using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Activities;
using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Models;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Interfaces;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Requests.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;

namespace SFA.DAS.Employer.Finance.Jobs.UnitTests.Activities;

[TestFixture]
public class FundingProjectionActivitiesWhenCallingEmployerFinanceJobsService
{
    private Mock<IEmployerFinanceJobsOuterService> _service;
    private FundingProjectionActivities _activities;

    [SetUp]
    public void Setup()
    {
        _service = new Mock<IEmployerFinanceJobsOuterService>();
        _activities = new FundingProjectionActivities(_service.Object);
    }

    [Test]
    public async Task GetImportLearnersContextActivity_WhenCalled_ShouldReturnTheContextForTheAccount()
    {
        // Arrange
        var response = new ImportLearnersContextResponse { PeriodEndPaymentDate = new DateOnly(2025, 11, 1) };
        _service.Setup(x => x.GetImportLearnersContextAsync(12345, It.IsAny<CancellationToken>())).ReturnsAsync(response);

        // Act
        var result = await _activities.GetImportLearnersContextActivity(12345, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [Test]
    public async Task GetCommittedApprenticeshipsActivity_WhenCalled_ShouldReturnTheRequestedPage()
    {
        // Arrange
        var input = new GetCommittedApprenticeshipsActivityInput(12345, true, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), 2, 100);
        var response = new CommittedApprenticeshipsResponse { TotalApprenticeshipsFound = 150 };
        _service.Setup(x => x.GetCommittedApprenticeshipsAsync(12345, true, input.LastSuccessfulImportDate, 2, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        // Act
        var result = await _activities.GetCommittedApprenticeshipsActivity(input, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [Test]
    public async Task ProcessApprenticeshipsActivity_WhenCalled_ShouldPassTheBatchToTheService()
    {
        // Arrange
        var input = new ProcessApprenticeshipsRequestData(12345, new DateOnly(2025, 11, 1), [], [new CommittedApprenticeship { Id = 1 }]);
        var response = new ImportLearnersBatchResponse { RecordsProcessed = 1 };
        _service.Setup(x => x.ProcessApprenticeshipsAsync(input, It.IsAny<CancellationToken>())).ReturnsAsync(response);

        // Act
        var result = await _activities.ProcessApprenticeshipsActivity(input, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [Test]
    public async Task GetApprenticeshipsAwaitingPaymentActivity_WhenCalled_ShouldReturnTheSummaries()
    {
        // Arrange
        var input = new GetApprenticeshipsAwaitingPaymentActivityInput(12345, new DateOnly(2025, 11, 1));
        var response = new List<ApprenticeshipPaymentSummary> { new() { ApprenticeshipId = 1 } };
        _service.Setup(x => x.GetApprenticeshipsAwaitingPaymentAsync(12345, input.PaymentDate, It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        // Act
        var result = await _activities.GetApprenticeshipsAwaitingPaymentActivity(input, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [Test]
    public async Task ProcessAwaitingPaymentActivity_WhenCalled_ShouldPassTheBatchToTheService()
    {
        // Arrange
        var input = new ProcessAwaitingPaymentRequestData(12345, new DateOnly(2025, 11, 1), [new ApprenticeshipPaymentSummary { ApprenticeshipId = 1 }]);
        var response = new ImportLearnersBatchResponse { RecordsProcessed = 1 };
        _service.Setup(x => x.ProcessAwaitingPaymentAsync(input, It.IsAny<CancellationToken>())).ReturnsAsync(response);

        // Act
        var result = await _activities.ProcessAwaitingPaymentActivity(input, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [Test]
    public async Task PostJobActivity_WhenCalled_ShouldPassJobAndPayloadToService()
    {
        // Arrange
        var input = new PostJobActivityInput(Guid.NewGuid(), new PostJobRequestData
        {
            AccountId = 12345,
            JobName = "ImportLearnersCost",
            JobState = "Completed",
            LastSuccessfulImportDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            LastAttemptedDate = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc),
            LastAttemptSuccessful = true,
            TotalRecordsLastRun = 10,
            FailedRecordsLastRun = 0
        });

        // Act
        await _activities.PostJobActivity(input, CancellationToken.None);

        // Assert
        _service.Verify(x => x.PostJobAsync(input.JobId, input.Payload, CancellationToken.None), Times.Once);
    }
}
