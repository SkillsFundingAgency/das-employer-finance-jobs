using System.Globalization;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Interfaces;
using SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;

namespace SFA.DAS.Employer.Finance.Jobs.Infrastructure.Requests.FundingProjection;

public sealed record GetImportLearnersContextRequest(long AccountId) : IApiRequest
{
    public string GetUrl => $"api/apprenticeship/import-learners/context?accountId={AccountId}";
    public object? Data => null;
}

public sealed record GetCommittedApprenticeshipsRequest(
    long AccountId,
    bool IsTransferOut,
    DateTime? LastSuccessfulImportDate,
    int PageNumber,
    int PageSize) : IApiRequest
{
    public string GetUrl
    {
        get
        {
            var url = $"api/apprenticeship/import-learners/apprenticeships?accountId={AccountId}&isTransferOut={IsTransferOut.ToString().ToLowerInvariant()}&pageNumber={PageNumber}&pageSize={PageSize}";

            return LastSuccessfulImportDate is { } lastSuccessfulImportDate
                ? $"{url}&lastSuccessfulImportDate={Uri.EscapeDataString(lastSuccessfulImportDate.ToString("o", CultureInfo.InvariantCulture))}"
                : url;
        }
    }

    public object? Data => null;
}

public sealed record ProcessApprenticeshipsRequest(ProcessApprenticeshipsRequestData Payload) : IApiRequest
{
    public string GetUrl => "api/apprenticeship/import-learners/apprenticeships/process";
    public object? Data { get; } = Payload;
}

public sealed record ProcessApprenticeshipsRequestData(
    long AccountId,
    DateOnly? PeriodEndPaymentDate,
    List<ProviderPaymentPriority> ProviderPaymentPriorities,
    List<CommittedApprenticeship> Apprenticeships);

public sealed record GetApprenticeshipsAwaitingPaymentRequest(long AccountId, DateOnly PaymentDate) : IApiRequest
{
    public string GetUrl => $"api/apprenticeship/import-learners/awaiting-payment?accountId={AccountId}&paymentDate={PaymentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
    public object? Data => null;
}

public sealed record ProcessAwaitingPaymentRequest(ProcessAwaitingPaymentRequestData Payload) : IApiRequest
{
    public string GetUrl => "api/apprenticeship/import-learners/awaiting-payment/process";
    public object? Data { get; } = Payload;
}

public sealed record ProcessAwaitingPaymentRequestData(
    long AccountId,
    DateOnly PaymentDate,
    List<ApprenticeshipPaymentSummary> Summaries);
