using Google.Cloud.BigQuery.V2;

public static class BigQueryUploader
{
    public static async Task UploadGroupsAsync(
        BigQueryClient client,
        Groups response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "groups",
            BigQueryRecordMapper.MapGroups(response.Results));
    }

    public static async Task UploadRulesAsync(
        BigQueryClient client,
        ApiResponseRules response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "rules",
            BigQueryRecordMapper.MapRules(response.Results));
    }

    public static async Task UploadLoginsAsync(
        BigQueryClient client,
        ApiResponseLogins response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "logins",
            BigQueryRecordMapper.MapLogins(response.Results));
    }

    public static async Task UploadEmployeesAsync(
        BigQueryClient client,
        ApiResponseBaseEmployee response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "employees",
            BigQueryRecordMapper.MapEmployees(response.Results));
    }

    public static async Task UploadTimecardsAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecards",
            BigQueryRecordMapper.MapTimecards(response));
    }

    public static async Task UploadTimecardPunchStatusAsync(
        BigQueryClient client,
        ApiResponseTimecardPunchStatus response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_punch_status",
            BigQueryRecordMapper.MapTimecardPunchStatus(response));
    }

    public static async Task UploadTimecardSummaryAsync(
        BigQueryClient client,
        ApiResponseTimecardSummary response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_summary",
            BigQueryRecordMapper.MapTimecardSummary(response));
    }

    public static async Task UploadTimeoffRequestsAsync(
        BigQueryClient client,
        ApiResponseTimeoffRequests response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timeoff_requests",
            BigQueryRecordMapper.MapTimeoffRequests(response.Results));
    }

    public static async Task UploadTimeoffRequestCategoriesAsync(
        BigQueryClient client,
        ApiResponseTimeoffRequestCategories response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timeoff_request_categories",
            BigQueryRecordMapper.MapTimeoffRequestCategories(response));
    }


    public static async Task UploadMetadataAsync(
        BigQueryClient client,
        IEnumerable<object> records)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "api_response_metadata",
            records);
    }


    public static IEnumerable<object> CollectMetadata(
        Groups groups,
        ApiResponseRules rules,
        ApiResponseLogins logins,
        ApiResponseBaseEmployee employees,
        ApiResponseTimecards timecards,
        ApiResponseTimecardPunchStatus punchStatus,
        ApiResponseTimecardSummary summary,
        ApiResponseTimeoffRequests timeoffRequests,
        ApiResponseTimeoffRequestCategories categories)
    {
        return new object[]
        {
            BigQueryRecordMapper.MapApiResponseMetadata(
                groups,
                "groups",
                groups.Results.Count),

            BigQueryRecordMapper.MapApiResponseMetadata(
                rules,
                "rules",
                rules.Results.Count),

            BigQueryRecordMapper.MapPagedResponseMetadata(
                logins,
                "logins"),

            BigQueryRecordMapper.MapPagedResponseMetadata(
                employees,
                "employees"),

            BigQueryRecordMapper.MapTimecardsMetadata(
                timecards),

            BigQueryRecordMapper.MapTimecardPunchStatusMetadata(
                punchStatus),

            BigQueryRecordMapper.MapTimecardSummaryMetadata(
                summary),

            BigQueryRecordMapper.MapPagedResponseMetadata(
                timeoffRequests,
                "timeoffRequests"),

            BigQueryRecordMapper.MapApiResponseMetadata(
                categories,
                "timeoffrequests/categories",
                categories.Results.Count)
        };
    }
}