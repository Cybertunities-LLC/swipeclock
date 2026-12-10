
using Google.Cloud.BigQuery.V2;
using System.Collections.Generic;

public static class BigQueryUploader
{
    // =========================================================
    // GROUPS
    // =========================================================

    public static async Task UploadGroupsAsync(
        BigQueryClient client,
        Groups response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "groups",
            BigQueryRecordMapper.MapGroups(response.Results));
    }


    // =========================================================
    // RULES
    // =========================================================

    public static async Task UploadRulesAsync(
        BigQueryClient client,
        ApiResponseRules response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "rules",
            BigQueryRecordMapper.MapRules(response.Results));
    }


    // =========================================================
    // LOGINS
    // =========================================================

    public static async Task UploadLoginsAsync(
        BigQueryClient client,
        ApiResponseLogins response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "logins",
            BigQueryRecordMapper.MapLogins(response.Results));
    }


    // =========================================================
    // EMPLOYEES
    // =========================================================

    public static async Task UploadEmployeesAsync(
        BigQueryClient client,
        ApiResponseBaseEmployee response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "employees",
            BigQueryRecordMapper.MapEmployees(response.Results));
    }


    // =========================================================
    // TIMECARDS
    // =========================================================

    public static async Task UploadTimecardsAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecards",
            BigQueryRecordMapper.MapTimecards(response));
    }


    // =========================================================
    // TIMECARD DATES
    // =========================================================

    public static async Task UploadTimecardDatesAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_dates",
            BigQueryTimecardRecordMapper
                .MapTimecardDates(response));
    }


    // =========================================================
    // TIMECARD LINES
    // =========================================================

    public static async Task UploadTimecardLinesAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_lines",
            BigQueryTimecardRecordMapper
                .MapTimecardLines(response));
    }


    // =========================================================
    // TIMECARD LINE VARIABLES
    // =========================================================

    public static async Task UploadTimecardLineVariablesAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_line_variables",
            BigQueryTimecardVariableMapper
                .MapTimecardLineVariables(response));
    }


    // =========================================================
    // TIMECARD LINE EDITS
    // =========================================================

    public static async Task UploadTimecardLineEditsAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_line_edits",
            BigQueryTimecardRecordMapper
                .MapTimecardLineEdits(response));
    }


    // =========================================================
    // TIMECARD LINE EDIT VARIABLES
    // =========================================================

    public static async Task UploadTimecardLineEditVariablesAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_line_edit_variables",
            BigQueryTimecardVariableMapper
                .MapTimecardLineEditVariables(response));
    }


    // =========================================================
    // TIMECARD SUMMARY CATEGORIES
    // =========================================================

    public static async Task UploadTimecardSummaryCategoriesAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_summary_categories",
            BigQueryTimecardRecordMapper
                .MapTimecardSummaryCategories(response));
    }


    // =========================================================
    // TIMECARD NOTIFICATIONS
    // =========================================================

    public static async Task UploadTimecardNotificationsAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_notifications",
            BigQueryTimecardRecordMapper
                .MapTimecardNotifications(response));
    }


    // =========================================================
    // TIMECARD APPROVALS
    // =========================================================

    public static async Task UploadTimecardApprovalsAsync(
        BigQueryClient client,
        ApiResponseTimecards response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_approvals",
            BigQueryTimecardApprovalMapper
                .MapTimecardApprovals(response));
    }


    // =========================================================
    // TIMECARD PUNCH STATUS
    // =========================================================

    public static async Task UploadTimecardPunchStatusAsync(
        BigQueryClient client,
        ApiResponseTimecardPunchStatus response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_punch_status",
            BigQueryRecordMapper
                .MapTimecardPunchStatus(response));
    }


    // =========================================================
    // TIMECARD SUMMARY
    // =========================================================

    public static async Task UploadTimecardSummaryAsync(
        BigQueryClient client,
        ApiResponseTimecardSummary response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timecard_summary",
            BigQueryRecordMapper.MapTimecardSummary(response));
    }


    // =========================================================
    // TIMEOFF REQUESTS
    // =========================================================

    public static async Task UploadTimeoffRequestsAsync(
        BigQueryClient client,
        ApiResponseTimeoffRequests response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timeoff_requests",
            BigQueryRecordMapper
                .MapTimeoffRequests(response.Results));
    }


    // =========================================================
    // TIMEOFF REQUEST CATEGORIES
    // =========================================================

    public static async Task UploadTimeoffRequestCategoriesAsync(
        BigQueryClient client,
        ApiResponseTimeoffRequestCategories response)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "timeoff_request_categories",
            BigQueryRecordMapper
                .MapTimeoffRequestCategories(response));
    }


    // =========================================================
    // API RESPONSE METADATA
    // =========================================================

    public static async Task UploadMetadataAsync(
        BigQueryClient client,
        IEnumerable<object> records)
    {
        await BigQueryHelper.UploadBatchAsync(
            client,
            "api_response_metadata",
            records);
    }


    // =========================================================
    // COLLECT API RESPONSE METADATA
    // =========================================================

    public static IEnumerable<object> CollectMetadata(
        Groups groups,
        ApiResponseRules rules,
        ApiResponseLogins logins,
        ApiResponseBaseEmployee employees,
        IReadOnlyList<ApiResponseTimecards> timecardPeriods,
        ApiResponseTimecardPunchStatus punchStatus,
        IReadOnlyList<ApiResponseTimecardSummary> summaryPeriods,
        ApiResponseTimeoffRequests timeoffRequests,
        ApiResponseTimeoffRequestCategories categories)
    {
        ArgumentNullException.ThrowIfNull(timecardPeriods);
        ArgumentNullException.ThrowIfNull(summaryPeriods);

        var records = new List<object>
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

            BigQueryRecordMapper.MapTimecardPunchStatusMetadata(
                punchStatus),

            BigQueryRecordMapper.MapPagedResponseMetadata(
                timeoffRequests,
                "timeoffrequests"),

            BigQueryRecordMapper.MapApiResponseMetadata(
                categories,
                "timeoffrequests/categories",
                categories.Results.Count)
        };


        // =====================================================
        // HISTORICAL TIMECARD METADATA
        // =====================================================

        foreach (var period in timecardPeriods)
        {
            records.Add(
                BigQueryRecordMapper.MapTimecardsMetadata(
                    period));
        }


        // =====================================================
        // HISTORICAL TIMECARD SUMMARY METADATA
        // =====================================================

        foreach (var period in summaryPeriods)
        {
            records.Add(
                BigQueryRecordMapper.MapTimecardSummaryMetadata(
                    period));
        }

        return records.AsReadOnly();
    }
}
