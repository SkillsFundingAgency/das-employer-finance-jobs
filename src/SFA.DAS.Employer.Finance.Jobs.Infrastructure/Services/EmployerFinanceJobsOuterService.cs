using Microsoft.Extensions.Logging;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Interfaces;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Requests.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.SharedApi.Interfaces;

namespace SFA.DAS.Employer.Finance.Jobs.Infrastructure.Services;

public class EmployerFinanceJobsOuterService(IEmployerFinanceJobsOuterApiClient apiClient,
    ILogger<EmployerFinanceJobsOuterService> logger) : IEmployerFinanceJobsOuterService
{
    public Task<ImportLearnersContextResponse> GetImportLearnersContextAsync(long accountId, CancellationToken cancellationToken) =>
        GetAsync<ImportLearnersContextResponse>(new GetImportLearnersContextRequest(accountId), "get the import learners context", cancellationToken);

    public Task<CommittedApprenticeshipsResponse> GetCommittedApprenticeshipsAsync(long accountId, bool isTransferOut, DateTime? lastSuccessfulImportDate, int pageNumber, int pageSize, CancellationToken cancellationToken) =>
        GetAsync<CommittedApprenticeshipsResponse>(
            new GetCommittedApprenticeshipsRequest(accountId, isTransferOut, lastSuccessfulImportDate, pageNumber, pageSize),
            $"get page {pageNumber} of committed apprenticeships",
            cancellationToken);

    public Task<ImportLearnersBatchResponse> ProcessApprenticeshipsAsync(ProcessApprenticeshipsRequestData payload, CancellationToken cancellationToken) =>
        PostAsync<ImportLearnersBatchResponse>(new ProcessApprenticeshipsRequest(payload), "process apprenticeships", cancellationToken);

    public Task<List<ApprenticeshipPaymentSummary>> GetApprenticeshipsAwaitingPaymentAsync(long accountId, DateOnly paymentDate, CancellationToken cancellationToken) =>
        GetAsync<List<ApprenticeshipPaymentSummary>>(
            new GetApprenticeshipsAwaitingPaymentRequest(accountId, paymentDate), "get apprenticeships awaiting payment", cancellationToken);

    public Task<ImportLearnersBatchResponse> ProcessAwaitingPaymentAsync(ProcessAwaitingPaymentRequestData payload, CancellationToken cancellationToken) =>
        PostAsync<ImportLearnersBatchResponse>(new ProcessAwaitingPaymentRequest(payload), "process apprenticeships awaiting payment", cancellationToken);

    public async Task PostJobAsync(Guid jobId, PostJobRequestData payload, CancellationToken cancellationToken)
    {
        logger.LogInformation("Updating job {JobId} with state {JobState}.", jobId, payload.JobState);
        try
        {
            var response = await apiClient.PostWithResponseCodeAsync<object>(new PostJobRequest(jobId, payload), cancellationToken);

            EnsureSuccess(response, $"update job {jobId}");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unable to update job {JobId} from EmployerFinanceJobs API.", jobId);
            throw;
        }
    }

    private async Task<TResponse> GetAsync<TResponse>(IApiRequest request, string operation, CancellationToken cancellationToken)
    {
        try
        {
            var response = await apiClient.GetWithResponseCodeAsync<TResponse>(request, cancellationToken);

            return GetBody(response, operation);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unable to {Operation} from EmployerFinanceJobs API.", operation);
            throw;
        }
    }

    private async Task<TResponse> PostAsync<TResponse>(IApiRequest request, string operation, CancellationToken cancellationToken)
    {
        try
        {
            var response = await apiClient.PostWithResponseCodeAsync<TResponse>(request, cancellationToken);

            return GetBody(response, operation);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unable to {Operation} from EmployerFinanceJobs API.", operation);
            throw;
        }
    }

    private static TResponse GetBody<TResponse>(ApiResponse<TResponse> response, string operation)
    {
        EnsureSuccess(response, operation);

        return response.Body
            ?? throw new InvalidOperationException($"EmployerFinanceJobs API returned an empty response when trying to {operation}.");
    }

    private static void EnsureSuccess<TResponse>(ApiResponse<TResponse> response, string operation)
    {
        if ((int)response.StatusCode is < 200 or > 299)
        {
            throw new HttpRequestException(
                $"EmployerFinanceJobs API failed to {operation}: {(int)response.StatusCode} ({response.StatusCode}). {response.ErrorContent}",
                null,
                response.StatusCode);
        }
    }
}
