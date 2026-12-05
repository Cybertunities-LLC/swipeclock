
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
    // TIMECARDS
    // =========================================================

    public static IEnumerable<object> MapTimecards(
        ApiResponseTimecards response)
    {
        return response.TimeCards.Select(timecard => new
        {
            timecard.SiteId,

            SnapshotAtUtc = BigQueryDataConverter.ToTimestamp(
                timecard.SnapshotAtUtc),

            EmployeeUniqueId = timecard.Employee?.UniqueID,
            EmployeeCode = timecard.Employee?.EmployeeCode,

            PayPeriodBeginDate = BigQueryDataConverter.ToDate(
                response.PayPeriodBeginDate),

            PayPeriodEndDate = BigQueryDataConverter.ToDate(
                response.PayPeriodEndDate),

            Employee = BigQueryDataConverter.ToJson(
                timecard.Employee),

            Approvals = BigQueryDataConverter.ToJson(
                timecard.Approvals),

            Summary = BigQueryDataConverter.ToJson(
                timecard.Summary),

            Dates = BigQueryDataConverter.ToJson(
                timecard.Dates),

            Notifications = BigQueryDataConverter.ToJson(
                timecard.Notifications)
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
                response.PunchCategories,
                response.IntelligentClock,
                response.SignatureText,
                response.TimeCardFields,
                response.UserPermissions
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
