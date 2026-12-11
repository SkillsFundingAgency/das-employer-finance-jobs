namespace SFA.DAS.Employer.Finance.Jobs.Infrastructure.Responses.FundingProjection;

public sealed record ImportLearnersContextResponse
{
    public DateOnly? PeriodEndPaymentDate { get; init; }
    public List<ProviderPaymentPriority> ProviderPaymentPriorities { get; init; } = [];
}

public sealed record ProviderPaymentPriority(long ProviderId, int PriorityOrder);

public sealed record CommittedApprenticeshipsResponse
{
    public int TotalApprenticeshipsFound { get; init; }
    public List<CommittedApprenticeship> Apprenticeships { get; init; } = [];
}

public sealed record CommittedApprenticeship
{
    public long Id { get; init; }
    public bool IsTransfer { get; init; }
    public string Uln { get; init; } = string.Empty;
    public DateTime DateOfBirth { get; init; }
    public DateTime StartDate { get; init; }
    public DateTime EndDate { get; init; }
    public long ProviderId { get; init; }
    public DateTime ApprovedOn { get; init; }
    public int LearningType { get; init; }
    public string ApprenticeshipStatus { get; init; } = string.Empty;
    public decimal? TotalAgreedPrice { get; init; }
    public DateTime? FreezedDate { get; init; }
}

public sealed record ApprenticeshipPaymentSummary
{
    public long ApprenticeshipId { get; init; }
    public long AccountId { get; init; }
    public bool IsTransfer { get; init; }
    public long Uln { get; init; }
    public DateOnly? Dob { get; init; }
    public string Status { get; init; } = string.Empty;
    public decimal TotalCost { get; init; }
    public decimal TotalPaid { get; init; }
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
    public long ProviderId { get; init; }
    public int? ProviderOrder { get; init; }
    public DateTime ApprovalDate { get; init; }
    public DateOnly? FirstApprovalDate { get; init; }
    public int LearningType { get; init; }
    public DateOnly? LastPaymentDate { get; init; }
    public decimal? LastPaymentAmount { get; init; }
    public DateTime? LastUpdatedDate { get; init; }
    public DateTime? FreezedDate { get; init; }
}

public sealed record ImportLearnersBatchResponse
{
    public int RecordsProcessed { get; init; }
    public int FailedRecordsCount { get; init; }
    public List<long> FailedApprenticeshipIds { get; init; } = [];
}
