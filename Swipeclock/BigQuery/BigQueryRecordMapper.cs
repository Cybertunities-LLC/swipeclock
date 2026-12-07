
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Swipeclock.Models;

public static class BigQueryRecordMapper
{
    // =========================================================
    // GROUPS
    // =========================================================

    public static IEnumerable<object> MapGroups(
        IEnumerable<Group> groups)
    {
        return groups.Select(group => new
        {
            group.SiteId,

            SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                group.SnapshotAtUtc),

            group.Name
        });
    }


    // =========================================================
    // RULES
    // =========================================================

    public static IEnumerable<object> MapRules(
        IEnumerable<Rule> rules)
    {
        return rules.Select(rule => new
        {
            rule.SiteId,

            SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                rule.SnapshotAtUtc),

            rule.Name,
            rule.Description,
            rule.Category,
            rule.Status,
            rule.EmpSelectorConfiguration,

            EnableOnOrAfterDate = BigQueryDataConverter.ToDate(
                rule.EnableOnOrAfterDate),

            rule.ConfigPageTitle,

            XmlConfiguration = BigQueryDataConverter.ToJson(
                rule.XmlConfiguration)
        });
    }


    // =========================================================
    // LOGINS
    // =========================================================

    public static IEnumerable<object> MapLogins(
        IEnumerable<Login> logins)
    {
        return logins.Select(login => new
        {
            login.SiteId,

            SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                login.SnapshotAtUtc),

            login.LoginName,
            login.FirstName,
            login.LastName,
            login.Phone,
            login.Email,

            Guid = BigQueryDataConverter.ToGuid(login.Guid),

            login.SiteNumber,
            login.SiteName,
            login.AccountType,
            login.AccountTypeNumber,
            login.HasLinkedEmployee
        });
    }


    // =========================================================
    // EMPLOYEES
    // =========================================================

    public static IEnumerable<object> MapEmployees(
        IEnumerable<Employee> employees)
    {
        return employees.Select(employee => new
        {
            employee.SiteId,

            SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                employee.SnapshotAtUtc),

            employee.RecordNumber,
            employee.EmployeeCode,
            employee.FirstName,
            employee.MiddleName,
            employee.LastName,
            employee.Designation,
            employee.Phone,
            employee.Email,

            StartDate = BigQueryDataConverter.ToDate(
                employee.StartDate),

            EndDate = BigQueryDataConverter.ToDate(
                employee.EndDate),

            employee.ExportBlock,
            employee.WebClockEnabled,
            employee.EnforceSchedule,
            employee.Name2,
            employee.MobilePunchEnabled,
            employee.MobileEnabled,

            EmployeeGuid = BigQueryDataConverter.ToGuid(
                employee.EmployeeGuid),

            Groups = BigQueryDataConverter.ToJson(
                employee.Groups),

            Identifiers = employee.Identifiers?
                .Select(identifier => new
                {
                    identifier.Id
                })
                .ToArray(),

            LoginInfo = employee.LoginInfo == null
                ? null
                : new
                {
                    LoginGuid = BigQueryDataConverter.ToGuid(
                        employee.LoginInfo.LoginGuid),

                    employee.LoginInfo.UnifiedLoginEnabled
                },

            States = employee.States?
                .Select(state => new
                {
                    EffectiveDate = BigQueryDataConverter.ToDate(
                        state.EffectiveDate),

                    Variables = BigQueryDataConverter.ToJson(
                        state.Variables)
                })
                .ToArray()
        });
    }


    // =========================================================
    // TIMECARDS - EXPANDED MAPPING
    // =========================================================

    public static IEnumerable<object> MapTimecards(
        ApiResponseTimecards response)
    {
        return response.TimeCards.Select(timecard =>
        {
            var employee = timecard.Employee;
            var approvals = timecard.Approvals;
            var approvalStatus = approvals?.Status;

            var days = timecard.Dates;
            var notifications = timecard.Notifications;

            // Calculate totals only when every daily record
            // contains a LinesTotal object.
            bool hasCompleteDailyTotals =
                days != null &&
                days.Count > 0 &&
                days.All(day => day?.LinesTotal != null);

            long? totalSeconds = null;
            long? nonOTSeconds = null;
            long? ot1Seconds = null;
            long? ot2Seconds = null;
            long? breakSeconds = null;
            long? unpaidSeconds = null;

            if (hasCompleteDailyTotals)
            {
                totalSeconds = days!.Sum(
                    day => day.LinesTotal!.Seconds);

                nonOTSeconds = days.Sum(
                    day => day.LinesTotal!.NonOTSeconds);

                ot1Seconds = days.Sum(
                    day => day.LinesTotal!.OT1Seconds);

                ot2Seconds = days.Sum(
                    day => day.LinesTotal!.OT2Seconds);

                breakSeconds = days.Sum(
                    day => day.LinesTotal!.BreakSeconds);

                unpaidSeconds = days.Sum(
                    day => day.LinesTotal!.UnpaidSeconds);
            }

            // Calculate collection counts.
            long? dayCount = days?.Count;

            long? lineCount = null;

            if (days != null &&
                days.All(day => day?.Lines != null))
            {
                lineCount = days.Sum(
                    day => (long)day.Lines.Count);
            }

            long? notificationCount = notifications?.Count;

            return new
            {
                // ---------------------------------------------
                // EXISTING SITE AND SNAPSHOT IDENTIFIERS
                // ---------------------------------------------

                timecard.SiteId,

                SnapshotAtUtc =
                    BigQueryDataConverter.ToTimestamp(
                        timecard.SnapshotAtUtc),

                // ---------------------------------------------
                // EXISTING EMPLOYEE IDENTIFIERS
                // ---------------------------------------------

                EmployeeUniqueId = employee?.UniqueID,
                EmployeeCode = employee?.EmployeeCode,

                // ---------------------------------------------
                // EXISTING PAY PERIOD INFORMATION
                // ---------------------------------------------

                PayPeriodBeginDate =
                    BigQueryDataConverter.ToDate(
                        response.PayPeriodBeginDate),

                PayPeriodEndDate =
                    BigQueryDataConverter.ToDate(
                        response.PayPeriodEndDate),

                // ---------------------------------------------
                // EXISTING JSON COLUMNS
                // ---------------------------------------------

                Employee = BigQueryDataConverter.ToJson(
                    timecard.Employee),

                Approvals = BigQueryDataConverter.ToJson(
                    timecard.Approvals),

                Summary = BigQueryDataConverter.ToJson(
                    timecard.Summary),

                Dates = BigQueryDataConverter.ToJson(
                    timecard.Dates),

                Notifications = BigQueryDataConverter.ToJson(
                    timecard.Notifications),

                // ---------------------------------------------
                // EXPANDED EMPLOYEE INFORMATION
                // ---------------------------------------------

                EmployeeFirstName = employee?.FirstName,
                EmployeeMiddleName = employee?.MiddleName,
                EmployeeLastName = employee?.LastName,

                EmployeeRevisionId = employee?.RevisionID,

                EmployeeDesignation = employee?.Designation,

                EmployeeStartDate =
                    BigQueryDataConverter.ToTimecardDate(
                        employee?.StartDate),

                EmployeeEndDate =
                    BigQueryDataConverter.ToTimecardDate(
                        employee?.EndDate),

                EmployeeSupervisor = employee?.Supervisor,

                EmployeeEnforceSchedule =
                    employee?.EnforceSchedule,

                EmployeeWebClockEnabled =
                    employee?.WebClockEnabled,

                EmployeeClockNumbers =
                    employee?.ClockNumbers?.ToArray()
                    ?? Array.Empty<string>(),

                // ---------------------------------------------
                // EMPLOYEE APPROVAL STATUS
                // ---------------------------------------------

                EmployeeApprovalLacking =
                    approvalStatus?.EmployeeApprovalLacking,

                EmployeeApprovalValid =
                    approvalStatus?.EmployeeApprovalValid,

                EmployeeApprovalWasInvalidated =
                    approvalStatus?.EmployeeApprovalWasInvalidated,

                EmployeeApprovalsEnabled =
                    approvalStatus?.EmployeeApprovalsEnabled,

                // ---------------------------------------------
                // SUPERVISOR APPROVAL STATUS
                // ---------------------------------------------

                SupervisorApprovalLacking =
                    approvalStatus?.SupervisorApprovalLacking,

                SupervisorApprovalValid =
                    approvalStatus?.SupervisorApprovalValid,

                SupervisorApprovalWasInvalidated =
                    approvalStatus?.SupervisorApprovalWasInvalidated,

                SupervisorApprovalsEnabled =
                    approvalStatus?.SupervisorApprovalsEnabled,

                SupervisorCanApproveTimeCard =
                    approvalStatus?.SupervisorCanApproveTimeCard,

                // ---------------------------------------------
                // MANAGEMENT APPROVAL STATUS
                // ---------------------------------------------

                ManagementApprovalLacking =
                    approvalStatus?.ManagementApprovalLacking,

                ManagementApprovalValid =
                    approvalStatus?.ManagementApprovalValid,

                ManagementApprovalWasInvalidated =
                    approvalStatus?.ManagementApprovalWasInvalidated,

                ManagementApprovalsEnabled =
                    approvalStatus?.ManagementApprovalsEnabled,

                // ---------------------------------------------
                // ADDITIONAL APPROVAL INFORMATION
                // ---------------------------------------------

                IssuableApprovalKind =
                    approvals?.IssuableApprovalKind,

                ApprovalHash = approvals?.Hash,

                // ---------------------------------------------
                // CALCULATED PAY PERIOD TOTALS
                // ---------------------------------------------

                TotalSeconds = totalSeconds,
                NonOTSeconds = nonOTSeconds,
                OT1Seconds = ot1Seconds,
                OT2Seconds = ot2Seconds,
                BreakSeconds = breakSeconds,
                UnpaidSeconds = unpaidSeconds,

                // ---------------------------------------------
                // COLLECTION COUNTS
                // ---------------------------------------------

                DayCount = dayCount,
                LineCount = lineCount,
                NotificationCount = notificationCount,

                // ---------------------------------------------
                // UNRECOGNIZED API PROPERTIES
                // ---------------------------------------------

                AdditionalData =
                    BigQueryDataConverter.ToJson(
                        timecard.AdditionalData)
            };
        });
    }


    // =========================================================
    // TIMECARD PUNCH STATUS
    // =========================================================

    public static IEnumerable<object> MapTimecardPunchStatus(
        ApiResponseTimecardPunchStatus response)
    {
        return new object[]
        {
            new
            {
                response.SiteId,

                SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                    response.SnapshotAtUtc),

                response.Site,

                PayPeriodBeginDate = BigQueryDataConverter.ToDate(
                    response.PayPeriod?.Begin),

                PayPeriodEndDate = BigQueryDataConverter.ToDate(
                    response.PayPeriod?.End),

                LastFinalizationDate = BigQueryDataConverter.ToDate(
                    response.Finalization?.Last),

                Employees = BigQueryDataConverter.ToJson(
                    response.Employees)
            }
        };
    }


    // =========================================================
    // TIMECARD SUMMARY
    // =========================================================

    public static IEnumerable<object> MapTimecardSummary(
        ApiResponseTimecardSummary response)
    {
        return response.TimeCards.Select(timecard => new
        {
            timecard.SiteId,

            SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                timecard.SnapshotAtUtc),

            EmployeeUniqueId = timecard.Employee?.UniqueID,
            EmployeeCode = timecard.Employee?.EmployeeCode,

            PayPeriodBeginDate = BigQueryDataConverter.ToDate(
                response.PayPeriod?.StartDate),

            PayPeriodEndDate = BigQueryDataConverter.ToDate(
                response.PayPeriod?.EndDate),

            IsFinalized = response.PayPeriod?.IsFinalized,

            timecard.MissCount,
            timecard.EditCount,
            timecard.AlertCount,
            timecard.LineCount,
            timecard.IsClockedInNow,

            Employee = BigQueryDataConverter.ToJson(
                timecard.Employee),

            Approvals = BigQueryDataConverter.ToJson(
                timecard.Approvals),

            Summary = BigQueryDataConverter.ToJson(
                timecard.Summary)
        });
    }


    // =========================================================
    // TIMEOFF REQUESTS
    // =========================================================

    public static IEnumerable<object> MapTimeoffRequests(
        IEnumerable<TimeoffRequest> requests)
    {
        return requests.Select(request => new
        {
            request.SiteId,

            SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                request.SnapshotAtUtc),

            AdditionalData = BigQueryDataConverter.ToJson(
                request.AdditionalData)
        });
    }


    // =========================================================
    // TIMEOFF REQUEST CATEGORIES
    // =========================================================

    public static IEnumerable<object> MapTimeoffRequestCategories(
        ApiResponseTimeoffRequestCategories response)
    {
        return response.Results.Select(category => new
        {
            response.SiteId,

            SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                response.SnapshotAtUtc),

            Category = category
        });
    }


    // =========================================================
    // GENERIC API RESPONSE METADATA
    // =========================================================

    public static object MapApiResponseMetadata(
        ApiResponseBase response,
        string endpoint,
        int? recordCount,
        object? metadata = null)
    {
        return new
        {
            response.SiteId,

            SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                response.SnapshotAtUtc),

            Endpoint = endpoint,
            RecordCount = recordCount,

            Metadata = BigQueryDataConverter.ToJson(metadata)
        };
    }


    // =========================================================
    // PAGINATED RESPONSE METADATA
    // =========================================================

    public static object MapPagedResponseMetadata<TItem>(
        ApiResponsePaged<TItem> response,
        string endpoint)
        where TItem : SwipeClockSiteRecordBase
    {
        return MapApiResponseMetadata(
            response,
            endpoint,
            response.Results.Count,
            new
            {
                response.TotalCount,
                response.TotalPages,
                response.PrevPageLink,
                response.NextPageLink,
                response.ResultCount
            });
    }


    // =========================================================
    // TIMECARDS RESPONSE METADATA
    // =========================================================

    public static object MapTimecardsMetadata(
        ApiResponseTimecards response)
    {
        return MapApiResponseMetadata(
            response,
            "timecards",
            response.TimeCards.Count,
            new
            {
                response.SiteTimeZone,
                response.LocalizationInfo,

                response.PayPeriodBeginDate,
                response.PayPeriodEndDate,
                response.PayPeriodPrevBeginDate,
                response.PayPeriodNextBeginDate,

                response.PunchInOutTypes,
                response.ClockPrompts,
                response.ClockPromptsG,
                response.PunchCategories,
                response.IntelligentClock,
                response.SignatureText,
                response.TimeCardFields,
                response.UserPermissions,

                AdditionalData =
                    BigQueryDataConverter.ToJson(
                        response.AdditionalData)
            });
    }


    // =========================================================
    // TIMECARD SUMMARY RESPONSE METADATA
    // =========================================================

    public static object MapTimecardSummaryMetadata(
        ApiResponseTimecardSummary response)
    {
        return MapApiResponseMetadata(
            response,
            "timecards/summary",
            response.TimeCards.Count,
            new
            {
                response.LocalizationInfo,
                response.PayPeriod,
                response.PunchInOutTypes,
                response.PunchCategories,
                response.Totals,
                response.Counts
            });
    }


    // =========================================================
    // TIMECARD PUNCH STATUS RESPONSE METADATA
    // =========================================================

    public static object MapTimecardPunchStatusMetadata(
        ApiResponseTimecardPunchStatus response)
    {
        return MapApiResponseMetadata(
            response,
            "timecards/punchstatus",
            response.Employees.Count,
            new
            {
                response.Site,
                response.PayPeriod,
                response.Finalization
            });
    }
}
