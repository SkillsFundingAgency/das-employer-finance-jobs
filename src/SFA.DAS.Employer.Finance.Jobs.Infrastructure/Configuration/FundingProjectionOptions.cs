namespace SFA.DAS.Employer.Finance.Jobs.Infrastructure.Configuration;

public class FundingProjectionOptions
{
    public const int DefaultApprenticeshipPageSize = 500;
    public const int DefaultBatchSize = 100;
    public const int DefaultMaxConcurrentBatches = 5;
    public const int DefaultHistoryRetentionHours = 24;

    private const int MaxAllowedApprenticeshipPageSize = 1000;
    private const int MaxAllowedBatchSize = 1000;
    private const int MaxAllowedConcurrentBatches = 50;
    private const int MaxAllowedHistoryRetentionHours = 24 * 30;

    public int ApprenticeshipPageSize { get; set; } = DefaultApprenticeshipPageSize;

    public int BatchSize { get; set; } = DefaultBatchSize;

    public int MaxConcurrentBatches { get; set; } = DefaultMaxConcurrentBatches;

    public int HistoryRetentionHours { get; set; } = DefaultHistoryRetentionHours;

    public static int GetApprenticeshipPageSizeOrDefault(int? value) =>
        GetBoundedOrDefault(value, DefaultApprenticeshipPageSize, MaxAllowedApprenticeshipPageSize);

    public static int GetBatchSizeOrDefault(int? value) =>
        GetBoundedOrDefault(value, DefaultBatchSize, MaxAllowedBatchSize);

    public static int GetMaxConcurrentBatchesOrDefault(int? value) =>
        GetBoundedOrDefault(value, DefaultMaxConcurrentBatches, MaxAllowedConcurrentBatches);

    public static int GetHistoryRetentionHoursOrDefault(int? value) =>
        GetBoundedOrDefault(value, DefaultHistoryRetentionHours, MaxAllowedHistoryRetentionHours);

    private static int GetBoundedOrDefault(int? value, int defaultValue, int maximumValue)
    {
        if (!value.HasValue || value.Value <= 0)
        {
            return defaultValue;
        }

        return Math.Min(value.Value, maximumValue);
    }
}
