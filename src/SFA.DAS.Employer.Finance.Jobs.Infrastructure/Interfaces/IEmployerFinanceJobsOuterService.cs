using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Requests.FundingProjection;

namespace SFA.DAS.Employer.Finance.Jobs.Infrastructure.Interfaces;

public interface IEmployerFinanceJobsOuterService
{
    Task<ImportLearnersContextResponse> GetImportLearnersContextAsync(long accountId, CancellationToken cancellationToken);
    Task<CommittedApprenticeshipsResponse> GetCommittedApprenticeshipsAsync(long accountId, bool isTransferOut, DateTime? lastSuccessfulImportDate, int pageNumber, int pageSize, CancellationToken cancellationToken);
    Task<ImportLearnersBatchResponse> ProcessApprenticeshipsAsync(ProcessApprenticeshipsRequestData payload, CancellationToken cancellationToken);
    Task<List<ApprenticeshipPaymentSummary>> GetApprenticeshipsAwaitingPaymentAsync(long accountId, DateOnly paymentDate, CancellationToken cancellationToken);
    Task<ImportLearnersBatchResponse> ProcessAwaitingPaymentAsync(ProcessAwaitingPaymentRequestData payload, CancellationToken cancellationToken);
    Task PostJobAsync(Guid jobId, PostJobRequestData payload, CancellationToken cancellationToken);
}
