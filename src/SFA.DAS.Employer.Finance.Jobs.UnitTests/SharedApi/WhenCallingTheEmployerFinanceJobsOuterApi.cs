using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using Microsoft.Extensions.Options;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Interfaces;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Requests.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.SharedApi;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.SharedApi.Configuration;
using SFA.DAS.Employer.Finance.Jobs.UnitTests.Helpers;

namespace SFA.DAS.Employer.Finance.Jobs.UnitTests.SharedApi;

public class WhenCallingTheEmployerFinanceJobsOuterApi
{
    // Gateway base urls include the api's path segment, which must be preserved
    private const string BaseUrl = "https://gateway.example.test/outer-api/";

    private static IEnumerable<TestCaseData> FundingProjectionRequests()
    {
        var jobId = Guid.NewGuid();
        yield return new TestCaseData(
                new GetImportLearnersContextRequest(12345),
                $"{BaseUrl}api/apprenticeship/import-learners/context?accountId=12345")
            .SetName("GetImportLearnersContextRequest");
        yield return new TestCaseData(
                new GetCommittedApprenticeshipsRequest(12345, false, null, 1, 100),
                $"{BaseUrl}api/apprenticeship/import-learners/apprenticeships?accountId=12345&isTransferOut=false&pageNumber=1&pageSize=100")
            .SetName("GetCommittedApprenticeshipsRequest_NeverImported");
        yield return new TestCaseData(
                new GetCommittedApprenticeshipsRequest(12345, true, new DateTime(2026, 1, 1, 10, 30, 0, DateTimeKind.Utc), 2, 100),
                $"{BaseUrl}api/apprenticeship/import-learners/apprenticeships?accountId=12345&isTransferOut=true&pageNumber=2&pageSize=100&lastSuccessfulImportDate=2026-01-01T10%3A30%3A00.0000000Z")
            .SetName("GetCommittedApprenticeshipsRequest_Incremental");
        yield return new TestCaseData(
                new ProcessApprenticeshipsRequest(new ProcessApprenticeshipsRequestData(12345, null, [], [])),
                $"{BaseUrl}api/apprenticeship/import-learners/apprenticeships/process")
            .SetName("ProcessApprenticeshipsRequest");
        yield return new TestCaseData(
                new GetApprenticeshipsAwaitingPaymentRequest(12345, new DateOnly(2025, 11, 1)),
                $"{BaseUrl}api/apprenticeship/import-learners/awaiting-payment?accountId=12345&paymentDate=2025-11-01")
            .SetName("GetApprenticeshipsAwaitingPaymentRequest");
        yield return new TestCaseData(
                new ProcessAwaitingPaymentRequest(new ProcessAwaitingPaymentRequestData(12345, new DateOnly(2025, 11, 1), [])),
                $"{BaseUrl}api/apprenticeship/import-learners/awaiting-payment/process")
            .SetName("ProcessAwaitingPaymentRequest");
        yield return new TestCaseData(
                new PostJobRequest(jobId, new PostJobRequestData
                {
                    AccountId = 12345,
                    JobState = "Completed",
                    LastSuccessfulImportDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    LastAttemptedDate = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc),
                    LastAttemptSuccessful = true,
                    TotalRecordsLastRun = 1,
                    FailedRecordsLastRun = 0
                }),
                $"{BaseUrl}api/jobs/{jobId}")
            .SetName("PostJobRequest");
    }

    [TestCaseSource(nameof(FundingProjectionRequests))]
    public async Task Then_The_Request_Is_Sent_Under_The_Apim_Base_Path(IApiRequest request, string expectedUrl)
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.JsonResponse("{}"));

        await CreateClient(handler).PostWithResponseCodeAsync<object>(request);

        handler.Requests.Single().RequestUri!.ToString().Should().Be(expectedUrl);
    }

    [Test]
    public async Task Then_An_Empty_Success_Body_Does_Not_Throw()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));

        var response = await CreateClient(handler).PostWithResponseCodeAsync<ImportLearnersBatchResponse>(
            new ProcessApprenticeshipsRequest(new ProcessApprenticeshipsRequestData(12345, null, [], [])));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Body.Should().BeNull();
    }

    private static OuterApiClient<EmployerFinanceJobsOuterApiConfiguration> CreateClient(StubHttpMessageHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri(BaseUrl) },
            Options.Create(new EmployerFinanceJobsOuterApiConfiguration { BaseUrl = BaseUrl, Key = "key" }));
}
