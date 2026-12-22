using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using Microsoft.Extensions.Logging;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Requests.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Services;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.SharedApi.Interfaces;

namespace SFA.DAS.Employer.Finance.Jobs.UnitTests.Services;

[TestFixture]
public class WhenCallingEmployerFinanceJobsOuterService
{
    private Mock<IEmployerFinanceJobsOuterApiClient> _apiClient;
    private EmployerFinanceJobsOuterService _service;

    [SetUp]
    public void Setup()
    {
        _apiClient = new Mock<IEmployerFinanceJobsOuterApiClient>();
        _service = new EmployerFinanceJobsOuterService(_apiClient.Object, Mock.Of<ILogger<EmployerFinanceJobsOuterService>>());
    }

    [Test]
    public async Task GetImportLearnersContextAsync_WhenCalled_ShouldGetTheContextForTheAccount()
    {
        // Arrange
        var response = new ImportLearnersContextResponse { PeriodEndPaymentDate = new DateOnly(2025, 11, 1) };
        _apiClient
            .Setup(c => c.GetWithResponseCodeAsync<ImportLearnersContextResponse>(
                It.Is<GetImportLearnersContextRequest>(r => r.AccountId == 12345), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiResponse<ImportLearnersContextResponse>(response, HttpStatusCode.OK, string.Empty));

        // Act
        var result = await _service.GetImportLearnersContextAsync(12345, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [Test]
    public async Task GetCommittedApprenticeshipsAsync_WhenCalled_ShouldGetTheRequestedPage()
    {
        // Arrange
        var lastSuccessfulImportDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var response = new CommittedApprenticeshipsResponse { TotalApprenticeshipsFound = 150 };
        _apiClient
            .Setup(c => c.GetWithResponseCodeAsync<CommittedApprenticeshipsResponse>(
                It.Is<GetCommittedApprenticeshipsRequest>(r =>
                    r.AccountId == 12345 &&
                    r.IsTransferOut &&
                    r.LastSuccessfulImportDate == lastSuccessfulImportDate &&
                    r.PageNumber == 2 &&
                    r.PageSize == 100), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiResponse<CommittedApprenticeshipsResponse>(response, HttpStatusCode.OK, string.Empty));

        // Act
        var result = await _service.GetCommittedApprenticeshipsAsync(12345, true, lastSuccessfulImportDate, 2, 100, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [Test]
    public async Task ProcessApprenticeshipsAsync_WhenCalled_ShouldPostTheBatch()
    {
        // Arrange
        var payload = new ProcessApprenticeshipsRequestData(12345, null, [], [new CommittedApprenticeship { Id = 1 }]);
        var response = new ImportLearnersBatchResponse { RecordsProcessed = 1 };
        _apiClient
            .Setup(c => c.PostWithResponseCodeAsync<ImportLearnersBatchResponse>(
                It.Is<ProcessApprenticeshipsRequest>(r => r.Payload == payload), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiResponse<ImportLearnersBatchResponse>(response, HttpStatusCode.OK, string.Empty));

        // Act
        var result = await _service.ProcessApprenticeshipsAsync(payload, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [Test]
    public async Task GetApprenticeshipsAwaitingPaymentAsync_WhenCalled_ShouldGetTheSummaries()
    {
        // Arrange
        var paymentDate = new DateOnly(2025, 11, 1);
        var response = new List<ApprenticeshipPaymentSummary> { new() { ApprenticeshipId = 1 } };
        _apiClient
            .Setup(c => c.GetWithResponseCodeAsync<List<ApprenticeshipPaymentSummary>>(
                It.Is<GetApprenticeshipsAwaitingPaymentRequest>(r => r.AccountId == 12345 && r.PaymentDate == paymentDate), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiResponse<List<ApprenticeshipPaymentSummary>>(response, HttpStatusCode.OK, string.Empty));

        // Act
        var result = await _service.GetApprenticeshipsAwaitingPaymentAsync(12345, paymentDate, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [Test]
    public async Task ProcessAwaitingPaymentAsync_WhenCalled_ShouldPostTheBatch()
    {
        // Arrange
        var payload = new ProcessAwaitingPaymentRequestData(12345, new DateOnly(2025, 11, 1), [new ApprenticeshipPaymentSummary { ApprenticeshipId = 1 }]);
        var response = new ImportLearnersBatchResponse { RecordsProcessed = 1 };
        _apiClient
            .Setup(c => c.PostWithResponseCodeAsync<ImportLearnersBatchResponse>(
                It.Is<ProcessAwaitingPaymentRequest>(r => r.Payload == payload), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiResponse<ImportLearnersBatchResponse>(response, HttpStatusCode.OK, string.Empty));

        // Act
        var result = await _service.ProcessAwaitingPaymentAsync(payload, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(response);
    }

    [TestCase(HttpStatusCode.NotFound)]
    [TestCase(HttpStatusCode.InternalServerError)]
    [TestCase(HttpStatusCode.GatewayTimeout)]
    public async Task ProcessApprenticeshipsAsync_WhenApiFails_ShouldThrowSoTheActivityIsRetried(HttpStatusCode statusCode)
    {
        // Arrange
        _apiClient
            .Setup(c => c.PostWithResponseCodeAsync<ImportLearnersBatchResponse>(It.IsAny<ProcessApprenticeshipsRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiResponse<ImportLearnersBatchResponse>(null, statusCode, "error"));

        // Act
        var act = () => _service.ProcessApprenticeshipsAsync(new ProcessApprenticeshipsRequestData(12345, null, [], []), CancellationToken.None);

        // Assert
        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(statusCode);
    }

    [TestCase(HttpStatusCode.NotFound)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public async Task GetCommittedApprenticeshipsAsync_WhenApiFails_ShouldThrow(HttpStatusCode statusCode)
    {
        // Arrange
        _apiClient
            .Setup(c => c.GetWithResponseCodeAsync<CommittedApprenticeshipsResponse>(It.IsAny<GetCommittedApprenticeshipsRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiResponse<CommittedApprenticeshipsResponse>(null, statusCode, "error"));

        // Act
        var act = () => _service.GetCommittedApprenticeshipsAsync(12345, false, null, 1, 100, CancellationToken.None);

        // Assert
        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(statusCode);
    }

    [Test]
    public async Task GetImportLearnersContextAsync_WhenResponseIsEmpty_ShouldThrow()
    {
        // Arrange
        _apiClient
            .Setup(c => c.GetWithResponseCodeAsync<ImportLearnersContextResponse>(It.IsAny<GetImportLearnersContextRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiResponse<ImportLearnersContextResponse>(null, HttpStatusCode.OK, string.Empty));

        // Act
        var act = () => _service.GetImportLearnersContextAsync(12345, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Test]
    public async Task PostJobAsync_WhenCalled_ShouldPostJobRequest()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var payload = CreateJobPayload();
        SetupPostJob(new ApiResponse<object>(null, HttpStatusCode.OK, string.Empty));

        // Act
        await _service.PostJobAsync(jobId, payload, CancellationToken.None);

        // Assert
        _apiClient.Verify(client => client.PostWithResponseCodeAsync<object>(
            It.Is<PostJobRequest>(request => request.JobId == jobId && request.Payload == payload),
            CancellationToken.None), Times.Once);
    }

    [Test]
    public async Task PostJobAsync_WhenApiFails_ShouldThrow()
    {
        // Arrange
        SetupPostJob(new ApiResponse<object>(null, HttpStatusCode.NotFound, string.Empty));

        // Act
        var act = () => _service.PostJobAsync(Guid.NewGuid(), CreateJobPayload(), CancellationToken.None);

        // Assert
        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private void SetupPostJob(ApiResponse<object> response) =>
        _apiClient
            .Setup(client => client.PostWithResponseCodeAsync<object>(It.IsAny<PostJobRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

    private static PostJobRequestData CreateJobPayload() =>
        new()
        {
            AccountId = 12345,
            JobName = "ImportLearnersCost",
            JobState = "Completed",
            LastSuccessfulImportDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            LastAttemptedDate = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc),
            LastAttemptSuccessful = true,
            TotalRecordsLastRun = 10,
            FailedRecordsLastRun = 0
        };
}
