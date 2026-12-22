namespace SFA.DAS.Employer.Finance.Jobs.Functions.FundingProjection.Models;

public sealed record GetCommittedApprenticeshipsActivityInput(
    long AccountId,
    bool IsTransferOut,
    DateTime? LastSuccessfulImportDate,
    int PageNumber,
    int PageSize);

public sealed record GetApprenticeshipsAwaitingPaymentActivityInput(long AccountId, DateOnly PaymentDate);
