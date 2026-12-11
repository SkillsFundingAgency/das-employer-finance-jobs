using Microsoft.Azure.Functions.Worker;
using SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Models;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Interfaces;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Requests.FundingProjection;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;

namespace SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Activities;

public class FundingProjectionActivities(IEmployerFinanceJobsOuterService employerFinanceJobsOuterService)
{
    [Function(nameof(GetImportLearnersContextActivity))]
    public Task<ImportLearnersContextResponse> GetImportLearnersContextActivity(
        [ActivityTrigger] long accountId,
        CancellationToken cancellationToken) =>
        employerFinanceJobsOuterService.GetImportLearnersContextAsync(accountId, cancellationToken);

    [Function(nameof(GetCommittedApprenticeshipsActivity))]
    public Task<CommittedApprenticeshipsResponse> GetCommittedApprenticeshipsActivity(
        [ActivityTrigger] GetCommittedApprenticeshipsActivityInput input,
        CancellationToken cancellationToken) =>
        employerFinanceJobsOuterService.GetCommittedApprenticeshipsAsync(
            input.AccountId, input.IsTransferOut, input.LastSuccessfulImportDate, input.PageNumber, input.PageSize, cancellationToken);

    [Function(nameof(ProcessApprenticeshipsActivity))]
    public Task<ImportLearnersBatchResponse> ProcessApprenticeshipsActivity(
        [ActivityTrigger] ProcessApprenticeshipsRequestData input,
        CancellationToken cancellationToken) =>
        employerFinanceJobsOuterService.ProcessApprenticeshipsAsync(input, cancellationToken);

    [Function(nameof(GetApprenticeshipsAwaitingPaymentActivity))]
    public Task<List<ApprenticeshipPaymentSummary>> GetApprenticeshipsAwaitingPaymentActivity(
        [ActivityTrigger] GetApprenticeshipsAwaitingPaymentActivityInput input,
        CancellationToken cancellationToken) =>
        employerFinanceJobsOuterService.GetApprenticeshipsAwaitingPaymentAsync(input.AccountId, input.PaymentDate, cancellationToken);

    [Function(nameof(ProcessAwaitingPaymentActivity))]
    public Task<ImportLearnersBatchResponse> ProcessAwaitingPaymentActivity(
        [ActivityTrigger] ProcessAwaitingPaymentRequestData input,
        CancellationToken cancellationToken) =>
        employerFinanceJobsOuterService.ProcessAwaitingPaymentAsync(input, cancellationToken);

    [Function(nameof(PostJobActivity))]
    public Task PostJobActivity(
        [ActivityTrigger] PostJobActivityInput input,
        CancellationToken cancellationToken) =>
        employerFinanceJobsOuterService.PostJobAsync(input.JobId, input.Payload, cancellationToken);
}
